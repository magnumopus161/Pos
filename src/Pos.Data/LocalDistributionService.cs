using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

public sealed class LocalDistributionService : IDistributionService, ILicenseStatusSource
{
    private sealed record PersistedState(
        DistributionSettings Settings,
        DateTimeOffset TrialStartedAt,
        DateTimeOffset LastObservedAt,
        SignedEnvelope? LicenseEnvelope = null,
        DateTimeOffset? LastOnlineValidation = null,
        SignedEnvelope? LatestManifestEnvelope = null);
    private sealed record ProtectedStateFile(string ProtectedPayload);

    private const int MaximumManifestBytes = 64 * 1024;
    private const long MaximumPackageBytes = 1024L * 1024 * 1024;
    private readonly string _dataDirectory;
    private readonly string _statePath;
    private readonly string _stateMarkerPath;
    private readonly string _handoverPendingPath;
    private readonly string _databasePath;
    private readonly string _startupStatusPath;
    private readonly HttpClient _http;
    private readonly string _applicationVersion;
    private readonly int _build;
    private readonly int _schemaVersion;
    private readonly string _updatePublicKeyPem;
    private readonly string _licensePublicKeyPem;
    private readonly Func<string, PackageSignatureVerification> _packageSignatureVerifier;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _downloadGate = new(1, 1);
    private readonly IDistributionStateProtector _stateProtector;

    public LocalDistributionService(string dataDirectory, string databasePath, HttpClient http,
        string applicationVersion, int build, int schemaVersion,
        string? updatePublicKeyPem = null, string? licensePublicKeyPem = null,
        Func<string, PackageSignatureVerification>? packageSignatureVerifier = null,
        IDistributionStateProtector? stateProtector = null)
    {
        Directory.CreateDirectory(dataDirectory);
        _dataDirectory = dataDirectory;
        _statePath = Path.Combine(dataDirectory, "distribution-state.json");
        _stateMarkerPath = Path.Combine(dataDirectory, ".distribution-state-initialized");
        _handoverPendingPath = Path.Combine(dataDirectory, ".handover-entitlement-pending");
        _startupStatusPath = Path.Combine(dataDirectory, "startup-safety.json");
        _databasePath = databasePath;
        _http = http;
        _applicationVersion = applicationVersion;
        _build = build;
        _schemaVersion = schemaVersion;
        _updatePublicKeyPem = NormalizePem(updatePublicKeyPem ?? Environment.GetEnvironmentVariable("POS_UPDATE_PUBLIC_KEY_PEM"));
        _licensePublicKeyPem = NormalizePem(licensePublicKeyPem ?? Environment.GetEnvironmentVariable("POS_LICENSE_PUBLIC_KEY_PEM"));
        _packageSignatureVerifier = packageSignatureVerifier ?? WindowsPackageSignatureVerifier.Verify;
        _stateProtector = stateProtector ?? new WindowsDistributionStateProtector();
    }

    public async Task<DistributionSettings> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        (await ReadAsync(cancellationToken)).Settings;

    public async Task SetSettingsAsync(DistributionSettings settings, CancellationToken cancellationToken = default)
    {
        await MutateAsync(state => state with { Settings = settings.Validate() }, cancellationToken);
    }

    // Shell reads still observe the anti-rollback clock and verify the signed state,
    // but do not inspect payment SQLite or installer/startup diagnostics.
    public async Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
        EvaluateLicense(await ObserveAsync(cancellationToken));

    public async Task<DistributionStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var state = await ObserveAsync(cancellationToken);
        var license = EvaluateLicense(state);
        var update = BuildUpdateStatus(state, await HasUnresolvedPaymentsAsync(cancellationToken));
        return new(_applicationVersion, _build, _schemaVersion, license, update, await ReadStartupStatusAsync(cancellationToken));
    }

    public async Task<UpdateStatus> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        var state = await ObserveAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(state.Settings.UpdateManifestUri))
            return BuildUpdateStatus(state, await HasUnresolvedPaymentsAsync(cancellationToken)) with { Message = "Chưa cấu hình kênh cập nhật." };
        if (string.IsNullOrWhiteSpace(_updatePublicKeyPem))
            throw new InvalidOperationException("Chưa cấu hình khóa xác minh cập nhật.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var requestUri = new Uri(state.Settings.UpdateManifestUri);
        using var response = await _http.GetAsync(requestUri, timeout.Token);
        response.EnsureSuccessStatusCode();
        if ((response.RequestMessage?.RequestUri ?? requestUri).Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("Manifest cập nhật chuyển hướng ra ngoài HTTPS.");
        if (response.Content.Headers.ContentLength is > MaximumManifestBytes)
            throw new InvalidDataException("Manifest cập nhật vượt quá giới hạn 64 KiB.");
        var manifestBytes = await ReadBoundedAsync(response.Content, MaximumManifestBytes, timeout.Token);
        var envelope = JsonSerializer.Deserialize<SignedEnvelope>(manifestBytes)
            ?? throw new InvalidDataException("Manifest cập nhật trống.");
        var manifest = SignedEnvelopeVerifier.Verify<UpdateManifest>(envelope, _updatePublicKeyPem);
        ValidateManifest(manifest, VerifiedManifest(state), state.Settings);
        state = await MutateAsync(current => current with { LatestManifestEnvelope = envelope }, cancellationToken);
        return BuildUpdateStatus(state, await HasUnresolvedPaymentsAsync(cancellationToken));
    }

    public async Task<VerifiedUpdatePackage> DownloadVerifiedUpdateAsync(CancellationToken cancellationToken = default)
    {
        await _downloadGate.WaitAsync(cancellationToken);
        try { return await DownloadVerifiedUpdateCoreAsync(cancellationToken); }
        finally { _downloadGate.Release(); }
    }

    private async Task<VerifiedUpdatePackage> DownloadVerifiedUpdateCoreAsync(CancellationToken cancellationToken)
    {
        var state = await ObserveAsync(cancellationToken);
        var status = BuildUpdateStatus(state, await HasUnresolvedPaymentsAsync(cancellationToken));
        if (!status.CanInstall || status.AvailableUpdate is null)
            throw new InvalidOperationException(status.Message);
        var manifest = status.AvailableUpdate;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(10));
        var requestUri = new Uri(manifest.PackageUri);
        using var response = await _http.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        response.EnsureSuccessStatusCode();
        if ((response.RequestMessage?.RequestUri ?? requestUri).Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("Gói cập nhật chuyển hướng ra ngoài HTTPS.");
        if (response.Content.Headers.ContentLength is > MaximumPackageBytes)
            throw new InvalidDataException("Gói cập nhật vượt quá giới hạn 1 GiB.");
        var directory = Path.Combine(_dataDirectory, "updates");
        Directory.CreateDirectory(directory);
        var extension = Path.GetExtension(new Uri(manifest.PackageUri).AbsolutePath).Equals(".msixbundle", StringComparison.OrdinalIgnoreCase)
            ? ".msixbundle" : ".msix";
        var target = Path.Combine(directory, $"BeansAndBills-{manifest.Version}-{manifest.Build}{extension}");
        var partial = target + ".partial" + extension;
        try
        {
            await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using var output = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long size = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, timeout.Token)) > 0)
            {
                size += read;
                if (size > MaximumPackageBytes) throw new InvalidDataException("Gói cập nhật vượt quá giới hạn 1 GiB.");
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
            }
            await output.FlushAsync(timeout.Token);
            output.Close();
            var actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual), Convert.FromHexString(manifest.PackageSha256)))
                throw new InvalidDataException("Checksum gói cập nhật không khớp manifest đã ký.");
            var signature = _packageSignatureVerifier(partial);
            if (!signature.IsValid)
                throw new InvalidDataException($"Chữ ký Authenticode của gói cập nhật không hợp lệ: {signature.Error}");
            if (!string.Equals(signature.SignerSubject, WindowsPackageSignatureVerifier.ExpectedPublisher, StringComparison.Ordinal))
                throw new InvalidDataException("Nhà phát hành gói cập nhật không khớp Beans & Bills.");
            if (!string.Equals(signature.PackageIdentity, WindowsPackageSignatureVerifier.ExpectedIdentity, StringComparison.Ordinal)
                || !string.Equals(signature.PackageVersion, $"{manifest.Version}.{manifest.Build}", StringComparison.Ordinal))
                throw new InvalidDataException("Identity hoặc version trong gói cập nhật không khớp manifest đã ký.");
            File.Move(partial, target, true);
            return new(target, actual, size, manifest, signature.SignerSubject, signature.SignerThumbprint);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
    }

    public event Action? LicenseChanged;

    public async Task<LicenseStatus> ImportLicenseAsync(SignedEnvelope envelope, CancellationToken cancellationToken = default)
    {
        var state = await ReadAsync(cancellationToken);
        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(envelope, _licensePublicKeyPem);
        var now = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(entitlement.LicenseId)
            || string.IsNullOrWhiteSpace(entitlement.Edition)
            || entitlement.ExpiresAt <= entitlement.IssuedAt
            || entitlement.IssuedAt > now.AddMinutes(5)
            || entitlement.OfflineGraceDays is < 0 or > 3650
            || entitlement.StoreLimit < 1
            || entitlement.DeviceLimit < 1)
            throw new InvalidDataException("Nội dung bản quyền không hợp lệ.");
        if (state.LicenseEnvelope is not null)
        {
            var existing = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(state.LicenseEnvelope, _licensePublicKeyPem);
            if (entitlement.IssuedAt < existing.IssuedAt || entitlement.ExpiresAt < existing.ExpiresAt)
                throw new InvalidDataException("Không thể hạ cấp bản quyền đã xác minh.");
        }
        state = await MutateAsync(current => current with
        {
            LicenseEnvelope = envelope,
            LastOnlineValidation = now,
            LastObservedAt = Max(current.LastObservedAt, now)
        }, cancellationToken);
        await SyncLocalStoreIdentityAsync(entitlement);
        LicenseChanged?.Invoke();
        return EvaluateLicense(state);
    }

    public Task DeferUpdateAsync(DateTimeOffset until, CancellationToken cancellationToken = default) =>
        MutateAsync(state => state with { Settings = (state.Settings with { DeferredUntil = until }).Validate() }, cancellationToken);

    private async Task SyncLocalStoreIdentityAsync(LicenseEntitlement entitlement)
    {
        try
        {
            var settings = new SqliteSettingsStore(_databasePath);
            var current = await settings.GetLocalStoreIdentityAsync();
            var next = current with
            {
                OrganizationId = string.IsNullOrWhiteSpace(entitlement.OrganizationId) ? current.OrganizationId : entitlement.OrganizationId,
                OrganizationName = string.IsNullOrWhiteSpace(entitlement.OrganizationName) ? current.OrganizationName : entitlement.OrganizationName,
                LicenseId = entitlement.LicenseId,
            };
            await settings.SetLocalStoreIdentityAsync(next);
        }
        catch
        {
            // License import must not fail only because optional branch metadata could not be cached.
        }
    }

    private LicenseStatus EvaluateLicense(PersistedState state)
    {
        LicenseEntitlement? entitlement = null;
        if (state.LicenseEnvelope is not null)
        {
            try { entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(state.LicenseEnvelope, _licensePublicKeyPem); }
            catch (InvalidDataException)
            {
                return new(LicenseState.Invalid, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0,
                    "Bản quyền lưu cục bộ không vượt qua xác minh.");
            }
        }
        return LicensePolicy.Evaluate(entitlement, state.TrialStartedAt, state.LastOnlineValidation,
            state.LastObservedAt, DateTimeOffset.UtcNow);
    }

    private UpdateStatus BuildUpdateStatus(PersistedState state, bool unresolved)
    {
        UpdateManifest? manifest = null;
        var invalidPersistedManifest = false;
        try
        {
            var candidate = VerifiedManifest(state);
            if (candidate is not null)
            {
                ValidateManifest(candidate, null, state.Settings);
                if (candidate.Build > _build) manifest = candidate;
            }
        }
        catch (InvalidDataException) { invalidPersistedManifest = true; }
        var deferred = state.Settings.DeferredUntil is { } until && until > DateTimeOffset.UtcNow;
        var canInstall = manifest is not null && !unresolved && !deferred;
        string? message;
        if (manifest is null)
        {
            message = invalidPersistedManifest ? "Manifest cập nhật lưu cục bộ không vượt qua xác minh."
            : "Ứng dụng đang ở phiên bản mới nhất hoặc chưa kiểm tra cập nhật.";
        }
        else
        {
            if (invalidPersistedManifest)
            {
                message = "Manifest cập nhật lưu cục bộ không vượt qua xác minh.";
            }
            else
            {
                if (deferred)
                {
                    message = unresolved ? "Phải đối soát phiên thanh toán chưa hoàn tất trước khi cập nhật."
            : $"Đã hoãn cập nhật đến {state.Settings.DeferredUntil:dd/MM/yyyy HH:mm}.";
                }
                else
                {
                    message = unresolved ? "Phải đối soát phiên thanh toán chưa hoàn tất trước khi cập nhật."
            : "Bản cập nhật đã xác minh và sẵn sàng cài đặt.";
                }
            }
        }

        return new(state.Settings.Channel, _applicationVersion, _build, manifest, unresolved, canInstall, message, DateTimeOffset.UtcNow);
    }

    private UpdateManifest? VerifiedManifest(PersistedState state) => state.LatestManifestEnvelope is null
        ? null
        : SignedEnvelopeVerifier.Verify<UpdateManifest>(state.LatestManifestEnvelope, _updatePublicKeyPem);

    private void ValidateManifest(UpdateManifest manifest, UpdateManifest? prior, DistributionSettings settings)
    {
        var now = DateTimeOffset.UtcNow;
        if (manifest.Channel != settings.Channel || manifest.Build <= _build
            || manifest.MinimumSchemaVersion > _schemaVersion || manifest.PublishedAt > now.AddMinutes(5)
            || manifest.ExpiresAt <= now || manifest.ExpiresAt <= manifest.PublishedAt)
            throw new InvalidDataException("Manifest cập nhật không tương thích hoặc đã hết hạn.");
        if (prior is not null && manifest != prior && (manifest.Build <= prior.Build || manifest.PublishedAt <= prior.PublishedAt))
            throw new InvalidDataException("Manifest cập nhật phải mới hơn trạng thái đã xác minh.");
        if (!Version.TryParse(manifest.Version, out _)
            || manifest.Version.Split('.').Length != 3
            || manifest.Version.Split('.').Any(part => !ushort.TryParse(part, out _))
            || manifest.Build is < 1 or > 65535
            || manifest.Version.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || manifest.Version.Contains(Path.DirectorySeparatorChar)
            || manifest.Version.Contains(Path.AltDirectorySeparatorChar)
            || !Uri.TryCreate(manifest.PackageUri, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || manifest.PackageSha256.Length != 64 || !manifest.PackageSha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Thông tin gói cập nhật không hợp lệ.");
    }

    private async Task<bool> HasUnresolvedPaymentsAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_databasePath)) return false;
        return await Task.Run(() =>
        {
            using var db = new SQLiteConnection(_databasePath, SQLiteOpenFlags.ReadOnly);
            var exists = db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='payment_sessions'") > 0;
            return exists && db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions WHERE Status <> ?", (int)PaymentSessionStatus.Paid) > 0;
        }, cancellationToken);
    }

    private async Task<PersistedState> ObserveAsync(CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return await MutateAsync(state => state with { LastObservedAt = Max(state.LastObservedAt, now) }, cancellationToken);
    }

    private async Task<PersistedState> MutateAsync(Func<PersistedState, PersistedState> update, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var state = update(await ReadUnsafeAsync(cancellationToken));
            var temp = _statePath + ".partial";
            var protectedPayload = await _stateProtector.ProtectAsync(JsonSerializer.SerializeToUtf8Bytes(state), cancellationToken);
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(new ProtectedStateFile(Convert.ToBase64String(protectedPayload))), cancellationToken);
            File.Move(temp, _statePath, true);
            if (!File.Exists(_stateMarkerPath)) await File.WriteAllTextAsync(_stateMarkerPath, "v1", cancellationToken);
            if (File.Exists(_handoverPendingPath)) File.Delete(_handoverPendingPath);
            return state;
        }
        finally { _gate.Release(); }
    }

    private async Task<PersistedState> ReadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try { return await ReadUnsafeAsync(cancellationToken); }
        finally { _gate.Release(); }
    }

    private async Task<PersistedState> ReadUnsafeAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(_statePath))
        {
            try
            {
                var file = JsonSerializer.Deserialize<ProtectedStateFile>(await File.ReadAllTextAsync(_statePath, cancellationToken))
                    ?? throw new InvalidDataException("Trạng thái phân phối không hợp lệ.");
                var payload = await _stateProtector.UnprotectAsync(Convert.FromBase64String(file.ProtectedPayload), cancellationToken);
                return JsonSerializer.Deserialize<PersistedState>(payload)
                    ?? throw new InvalidDataException("Trạng thái phân phối không hợp lệ.");
            }
            catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException)
            {
                throw new InvalidDataException("Trạng thái phân phối đã bị thay đổi hoặc không thuộc thiết bị này.", ex);
            }
        }
        if (File.Exists(_handoverPendingPath) && File.Exists(_stateMarkerPath) &&
            File.Exists(Path.Combine(_dataDirectory, "handover-import.json")))
            // Pending is consumed on first protected write. A subsequent deleted protected state
            // cannot reopen this path, even while the import receipt remains in the profile.
            return new(new DistributionSettings(), DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow);
        if (File.Exists(_stateMarkerPath))
            throw new InvalidDataException("Trạng thái phân phối đã bị xóa; cần hỗ trợ xác minh trước khi tiếp tục bán hàng.");
        var now = DateTimeOffset.UtcNow;
        var channel = Enum.TryParse<ReleaseChannel>(Environment.GetEnvironmentVariable("POS_RELEASE_CHANNEL"), true, out var configuredChannel)
            ? configuredChannel : ReleaseChannel.Stable;
        var settings = new DistributionSettings(channel, Environment.GetEnvironmentVariable("POS_UPDATE_MANIFEST_URI") ?? "");
        return new(settings.Validate(), now, now);
    }

    private async Task<StartupSafetyStatus> ReadStartupStatusAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_startupStatusPath)) return new(StartupSafetyState.Ready, DateTimeOffset.UtcNow, "Chưa có migration cần kiểm tra.");
        return JsonSerializer.Deserialize<StartupSafetyStatus>(await File.ReadAllTextAsync(_startupStatusPath, cancellationToken))
            ?? new(StartupSafetyState.Blocked, DateTimeOffset.UtcNow, "Không đọc được trạng thái an toàn khởi động.");
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, int maximumBytes, CancellationToken cancellationToken)
    {
        await using var input = await content.ReadAsStreamAsync(cancellationToken);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (output.Length + read > maximumBytes)
                throw new InvalidDataException("Manifest cập nhật vượt quá giới hạn 64 KiB.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        return output.ToArray();
    }

    private static DateTimeOffset Max(DateTimeOffset left, DateTimeOffset right) => left >= right ? left : right;
    private static string NormalizePem(string? value) => value?.Replace("\\n", "\n", StringComparison.Ordinal) ?? "";
}

public static class WindowsPackageSignatureVerifier
{
    public const string ExpectedIdentity = "BeansAndBills.POS";
    public const string ExpectedPublisher = "CN=Beans and Bills";
    private const uint WtdUiNone = 2;
    private const uint WtdRevokeNone = 0;
    private const uint WtdChoiceFile = 1;
    private const uint WtdStateActionIgnore = 0;
    private const uint WtdCacheOnlyUrlRetrieval = 0x00001000;
    private static readonly Guid GenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    public static PackageSignatureVerification Verify(string path)
    {
        if (!OperatingSystem.IsWindows())
            return new(false, Error: "Chỉ Windows mới xác minh được chữ ký MSIX.");
        if (!File.Exists(path)) return new(false, Error: "Không tìm thấy gói cập nhật.");

        IntPtr filePointer = IntPtr.Zero;
        try
        {
            var fileInfo = new WinTrustFileInfo
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(),
                FilePath = path
            };
            filePointer = Marshal.AllocCoTaskMem(Marshal.SizeOf<WinTrustFileInfo>());
            Marshal.StructureToPtr(fileInfo, filePointer, false);
            var trustData = new WinTrustData
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
                UiChoice = WtdUiNone,
                RevocationChecks = WtdRevokeNone,
                UnionChoice = WtdChoiceFile,
                FileInfoPointer = filePointer,
                StateAction = WtdStateActionIgnore,
                ProviderFlags = WtdCacheOnlyUrlRetrieval
            };
            var action = GenericVerifyV2;
            var result = WinVerifyTrust(IntPtr.Zero, ref action, ref trustData);
            if (result != 0) return new(false, Error: $"WinVerifyTrust trả về 0x{result:X8}.");

            var identity = ReadPackageIdentity(path);
            if (string.IsNullOrWhiteSpace(identity.Publisher) || string.IsNullOrWhiteSpace(identity.Name) || string.IsNullOrWhiteSpace(identity.Version))
                return new(false, Error: "Không đọc được identity từ AppxManifest.xml đã ký.");
            return new(true, identity.Publisher, PackageIdentity: identity.Name, PackageVersion: identity.Version);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return new(false, Error: ex.Message);
        }
        finally
        {
            if (filePointer != IntPtr.Zero)
            {
                Marshal.DestroyStructure<WinTrustFileInfo>(filePointer);
                Marshal.FreeCoTaskMem(filePointer);
            }
        }
    }

    public static (string Name, string Publisher, string Version) ReadPackageIdentity(string path)
    {
        using var archive = System.IO.Compression.ZipFile.OpenRead(path);
        var entry = archive.Entries.FirstOrDefault(candidate =>
            candidate.FullName.Equals("AppxManifest.xml", StringComparison.OrdinalIgnoreCase)
            || candidate.FullName.Equals("AppxMetadata/AppxBundleManifest.xml", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("Gói MSIX/MSIXBundle không có manifest identity.");
        using var stream = entry.Open();
        var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = System.Xml.XmlReader.Create(stream, settings);
        var document = new System.Xml.XmlDocument { XmlResolver = null };
        document.Load(reader);
        var identity = document.SelectSingleNode("/*[local-name()='Package' or local-name()='Bundle']/*[local-name()='Identity']")
            ?? throw new InvalidDataException("Gói MSIX/MSIXBundle không có identity.");
        return (identity.Attributes?["Name"]?.Value ?? "", identity.Attributes?["Publisher"]?.Value ?? "", identity.Attributes?["Version"]?.Value ?? "");
    }

    [DllImport("wintrust.dll", ExactSpelling = true, PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr windowHandle, ref Guid actionId, ref WinTrustData trustData);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        [MarshalAs(UnmanagedType.LPWStr)] public string FilePath;
        public IntPtr FileHandle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustData
    {
        public uint StructSize;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfoPointer;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }
}

public static class StartupSafetyGuard
{
    public const long MinimumReserveBytes = 256L * 1024 * 1024;

    public static StartupSafetyStatus Prepare(string dataDirectory, string databasePath, int targetSchemaVersion,
        Func<string, long>? availableSpaceBytes = null)
    {
        Directory.CreateDirectory(dataDirectory);
        var statusPath = Path.Combine(dataDirectory, "startup-safety.json");
        var now = DateTimeOffset.UtcNow;
        if (!File.Exists(databasePath)) return Write(statusPath, new(StartupSafetyState.Ready, now, "Cài đặt mới; chưa có database cần migration."));
        var size = new FileInfo(databasePath).Length;
        var required = checked(size * 2 + MinimumReserveBytes);
        // Callers on Android must use StatFs for the actual /data mount. DriveInfo("/")
        // measures the read-only system partition, not the sandbox filesystem.
        var available = availableSpaceBytes is null
            ? new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dataDirectory))!).AvailableFreeSpace
            : availableSpaceBytes(dataDirectory);
        if (available < required)
            return Write(statusPath, new(StartupSafetyState.Blocked, now,
                $"Không đủ dung lượng để backup trước migration. Cần {required} byte, còn {available} byte.", RequiredBytes: required, AvailableBytes: available));
        try
        {
            using (var source = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly))
                if (!string.Equals(source.ExecuteScalar<string>("PRAGMA integrity_check"), "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Database không vượt qua integrity_check.");
            var backupDirectory = Path.Combine(dataDirectory, "backups", "pre-migration");
            Directory.CreateDirectory(backupDirectory);
            var backupPath = Path.Combine(backupDirectory, $"schema-{targetSchemaVersion}-{now:yyyyMMdd-HHmmss}.db3");
            using (var source = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.SharedCache))
                source.Backup(backupPath, "main");
            using (var verify = new SQLiteConnection(backupPath, SQLiteOpenFlags.ReadOnly))
                if (!string.Equals(verify.ExecuteScalar<string>("PRAGMA integrity_check"), "ok", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Backup trước migration không hợp lệ.");
            return Write(statusPath, new(StartupSafetyState.Ready, now, "Đã xác minh database và backup trước migration.", backupPath, required, available));
        }
        catch (Exception ex)
        {
            return Write(statusPath, new(StartupSafetyState.Blocked, now,
                $"Đã chặn khởi động để bảo vệ dữ liệu: {ex.Message} Hãy khôi phục backup hoặc liên hệ hỗ trợ.", RequiredBytes: required, AvailableBytes: available));
        }
    }

    public static string ResolveStableDataDirectory(string? localAppData = null) =>
        Path.Combine(localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeansAndBills", "POS");

    public static void MigrateLegacyData(string legacyDirectory, string stableDirectory)
    {
        if (Path.GetFullPath(legacyDirectory).Equals(Path.GetFullPath(stableDirectory), StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(legacyDirectory)) return;
        Directory.CreateDirectory(stableDirectory);
        var sources = Directory.EnumerateFiles(legacyDirectory, "*", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith("-wal", StringComparison.OrdinalIgnoreCase)
                && !path.EndsWith("-shm", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var missingBytes = sources.Where(source => !File.Exists(Path.Combine(stableDirectory, Path.GetRelativePath(legacyDirectory, source))))
            .Sum(source => new FileInfo(source).Length);
        var root = Path.GetPathRoot(Path.GetFullPath(stableDirectory))!;
        if (new DriveInfo(root).AvailableFreeSpace < checked(missingBytes + MinimumReserveBytes))
            throw new IOException("Không đủ dung lượng để sao chép và xác minh dữ liệu ứng dụng cũ.");

        foreach (var source in sources)
        {
            var relative = Path.GetRelativePath(legacyDirectory, source);
            var target = Path.Combine(stableDirectory, relative);
            if (File.Exists(target)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var partial = target + ".migrating";
            try
            {
                if (Path.GetFileName(source).Equals("pos.db3", StringComparison.OrdinalIgnoreCase))
                {
                    using (var database = new SQLiteConnection(source, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache))
                    {
                        if (!string.Equals(database.ExecuteScalar<string>("PRAGMA integrity_check"), "ok", StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Database cũ không vượt qua integrity_check.");
                        database.Backup(partial, "main");
                    }
                    using var verify = new SQLiteConnection(partial, SQLiteOpenFlags.ReadOnly);
                    if (!string.Equals(verify.ExecuteScalar<string>("PRAGMA integrity_check"), "ok", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Bản sao database cũ không hợp lệ.");
                }
                else
                {
                    File.Copy(source, partial, true);
                    if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(File.ReadAllBytes(source)), SHA256.HashData(File.ReadAllBytes(partial))))
                        throw new IOException($"Không xác minh được dữ liệu cũ: {relative}");
                }
                File.Move(partial, target);
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }
    }

    private static StartupSafetyStatus Write(string path, StartupSafetyStatus status)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(status));
        return status;
    }
}
