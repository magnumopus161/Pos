using System.Globalization;
using System.Text.Json;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

[ReactiveBindable]
public sealed partial class SupportDiagnosticsModel
{
    private readonly ISupportDiagnosticsService _diagnostics;
    private readonly ISettingsStore _settings;
    private readonly IDistributionService _distribution;
    private readonly IAppSelfUpdateService? _selfUpdate;
    private PortalReleaseItem? _availablePortalRelease;

    public SupportDiagnosticsModel(
        ISupportDiagnosticsService diagnostics,
        ISettingsStore settings,
        IDistributionService distribution,
        IAppSelfUpdateService? selfUpdate = null)
    {
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _distribution = distribution ?? throw new ArgumentNullException(nameof(distribution));
        _selfUpdate = selfUpdate;
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    // Hardware tests
    public IState<string> EndpointInput => State<string>.Value(this, () => "127.0.0.1:9100");
    public IState<string> ReceiptResultText => State<string>.Value(this, () => string.Empty);
    public IState<string> LabelResultText => State<string>.Value(this, () => string.Empty);
    public IState<string> NetworkResultText => State<string>.Value(this, () => string.Empty);

    // Local store identity
    public IState<string> OrganizationText => State<string>.Value(this, () => "Chưa đặt");
    public IState<string> StoreText => State<string>.Value(this, () => "Chưa đặt");
    public IState<string> DeviceText => State<string>.Value(this, () => "Chưa đặt");
    public IState<string> LicenseIdText => State<string>.Value(this, () => "Chưa gán");

    // Distribution & license
    public IState<string> AppBuildText => State<string>.Value(this, () => string.Empty);
    public IState<string> SchemaChannelText => State<string>.Value(this, () => string.Empty);
    public IState<string> PlanText => State<string>.Value(this, () => string.Empty);
    public IState<string> LicenseStateText => State<string>.Value(this, () => string.Empty);
    public IState<string> SupportUntilText => State<string>.Value(this, () => string.Empty);
    public IState<string> LimitsText => State<string>.Value(this, () => string.Empty);
    public IState<string> ModulesText => State<string>.Value(this, () => string.Empty);
    public IState<string> StartupSafetyText => State<string>.Value(this, () => string.Empty);
    public IState<string> LicenseMessageText => State<string>.Value(this, () => string.Empty);
    public IState<string> UpdateMessageText => State<string>.Value(this, () => string.Empty);
    public IState<string> ReleaseNotesText => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasAvailableUpdate => State<bool>.Value(this, () => false);
    public IState<bool> CanDownloadUpdate => State<bool>.Value(this, () => false);
    public IState<bool> HasUnresolvedPayments => State<bool>.Value(this, () => false);
    public IState<string> BackupBeforeMigrationText => State<string>.Value(this, () => string.Empty);

    public IState<string> LicenseFilePathInput => State<string>.Value(this, () => string.Empty);
    public IState<string> LicenseFileError => State<string>.Value(this, () => string.Empty);
    public IState<string> DistributionError => State<string>.Value(this, () => string.Empty);
    public IState<string> VerifiedUpdateText => State<string>.Value(this, () => string.Empty);

    // Fast portal self-update (Windows unpackaged & Android APK)
    public IState<string> PortalFeedUrlInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PortalUpdateStatusText => State<string>.Value(this, () => string.Empty);
    public IState<string> PortalReleaseNotesText => State<string>.Value(this, () => string.Empty);
    public IState<string> PortalUpdateError => State<string>.Value(this, () => string.Empty);
    public IState<bool> CanInstallPortalUpdate => State<bool>.Value(this, () => false);
    public IState<bool> IsPortalUpdateBusy => State<bool>.Value(this, () => false);

    // Exported bundle
    public IState<string> BundleFileNameText => State<string>.Value(this, () => string.Empty);
    public IState<string> BundleDetailsText => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.SupportEnabled, ct);
        await LoadIdentityAndDistributionAsync(ct);
    }

    private async Task LoadIdentityAndDistributionAsync(CancellationToken ct)
    {
        try
        {
            var identity = await _settings.GetLocalStoreIdentityAsync().ConfigureAwait(false);
            await OrganizationText.UpdateAsync(_ => DisplayValue(identity.OrganizationName, identity.OrganizationId), ct);
            await StoreText.UpdateAsync(_ => DisplayValue(identity.StoreName, identity.StoreCode), ct);
            await DeviceText.UpdateAsync(_ => DisplayValue(identity.DeviceName, identity.DeviceId), ct);
            await LicenseIdText.UpdateAsync(_ => DisplayValue(identity.LicenseId, "Chưa gán"), ct);
        }
        catch { }

        try
        {
            var status = await _distribution.GetStatusAsync(ct).ConfigureAwait(false);
            await ApplyDistributionStatusAsync(status, ct);
        }
        catch (Exception ex) { await DistributionError.UpdateAsync(_ => ex.Message, ct); }

        if (_selfUpdate is not null)
        {
            try
            {
                var feedUrl = await _selfUpdate.GetFeedUrlAsync(ct).ConfigureAwait(false);
                await PortalFeedUrlInput.UpdateAsync(_ => feedUrl, ct);
            }
            catch { }
        }
    }

    private async Task ApplyDistributionStatusAsync(DistributionStatus s, CancellationToken ct)
    {
        await AppBuildText.UpdateAsync(_ => $"{s.ApplicationVersion} / {s.Build}", ct);
        await SchemaChannelText.UpdateAsync(_ => $"{s.SchemaVersion} / {(s.Update.Channel == ReleaseChannel.Pilot ? "Pilot" : "Stable")}", ct);
        await PlanText.UpdateAsync(_ => PlanLabel(s.License), ct);
        await LicenseStateText.UpdateAsync(_ => $"{LicenseLabel(s.License.State)} · {LicenseTermLabel(s.License)}", ct);
        await SupportUntilText.UpdateAsync(_ => SupportUntilLabel(s.License), ct);
        await LimitsText.UpdateAsync(_ => $"{s.License.StoreLimit} chi nhánh · {s.License.DeviceLimit} thiết bị", ct);
        await ModulesText.UpdateAsync(_ => s.License.LicensedModules.Count == 0 ? "Tất cả chức năng" : $"{s.License.LicensedModules.Count} module đã cấp", ct);
        await StartupSafetyText.UpdateAsync(_ => s.StartupSafety.State == StartupSafetyState.Ready ? "Sẵn sàng" : "Đã chặn", ct);
        await LicenseMessageText.UpdateAsync(_ => s.License.Message, ct);
        await UpdateMessageText.UpdateAsync(_ => s.Update.Message, ct);
        await ReleaseNotesText.UpdateAsync(_ => s.Update.AvailableUpdate?.ReleaseNotes ?? string.Empty, ct);
        await HasAvailableUpdate.SetAsync(s.Update.AvailableUpdate is not null, ct);
        await CanDownloadUpdate.SetAsync(s.Update.CanInstall, ct);
        await HasUnresolvedPayments.SetAsync(s.Update.HasUnresolvedPayments, ct);
        await BackupBeforeMigrationText.UpdateAsync(_ => s.StartupSafety.BackupPath ?? string.Empty, ct);
    }

    public async ValueTask TestReceiptPrinterAsync(CancellationToken ct = default)
        => await RunHardwareTestAsync(HardwareTestKind.ReceiptPrinter, ct);

    public async ValueTask TestLabelPrinterAsync(CancellationToken ct = default)
        => await RunHardwareTestAsync(HardwareTestKind.LabelPrinter, ct);

    public async ValueTask TestNetworkEndpointAsync(CancellationToken ct = default)
        => await RunHardwareTestAsync(HardwareTestKind.NetworkEndpoint, ct);

    private async ValueTask RunHardwareTestAsync(HardwareTestKind kind, CancellationToken ct)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var result = kind switch
            {
                HardwareTestKind.ReceiptPrinter => await _diagnostics.TestReceiptPrinterAsync(ct).ConfigureAwait(false),
                HardwareTestKind.LabelPrinter => await _diagnostics.TestLabelPrinterAsync(ct).ConfigureAwait(false),
                _ => await _diagnostics.TestNetworkEndpointAsync(await EndpointInput ?? string.Empty, ct).ConfigureAwait(false)
            };
            var suffix = result.CorrelationId.Length >= 8 ? result.CorrelationId[^8..] : result.CorrelationId;
            var summary = $"{StateLabel(result.State)} — {result.Message} · {result.Attempts} lần · ID {suffix}";
            switch (kind)
            {
                case HardwareTestKind.ReceiptPrinter: await ReceiptResultText.UpdateAsync(_ => summary, ct); break;
                case HardwareTestKind.LabelPrinter: await LabelResultText.UpdateAsync(_ => summary, ct); break;
                default: await NetworkResultText.UpdateAsync(_ => summary, ct); break;
            }
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async ValueTask ImportLicenseFromPathAsync(CancellationToken ct = default)
    {
        await LicenseFileError.UpdateAsync(_ => string.Empty, ct);
        await DistributionError.UpdateAsync(_ => string.Empty, ct);
        var path = (await LicenseFilePathInput ?? string.Empty).Trim();
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new InvalidDataException("Không tìm thấy file bản quyền tại đường dẫn đã nhập.");
            var info = new FileInfo(path);
            if (info.Length == 0) throw new InvalidDataException("File bản quyền trống.");
            if (info.Length > 64 * 1024) throw new InvalidDataException("File bản quyền vượt quá 64 KB.");

            await using var stream = File.OpenRead(path);
            SignedEnvelope envelope;
            try
            {
                envelope = await JsonSerializer.DeserializeAsync<SignedEnvelope>(stream, cancellationToken: ct).ConfigureAwait(false)
                    ?? throw new InvalidDataException("File bản quyền trống.");
            }
            catch (JsonException) { throw new InvalidDataException("File bản quyền không đúng định dạng JSON."); }

            await _distribution.ImportLicenseAsync(envelope, ct).ConfigureAwait(false);
            await LicenseFilePathInput.UpdateAsync(_ => string.Empty, ct);
            await LoadIdentityAndDistributionAsync(ct);
            await SetFeedbackAsync("Đã kích hoạt bản quyền.", isError: false, ct);
        }
        catch (InvalidDataException ex) { await LicenseFileError.UpdateAsync(_ => ex.Message, ct); }
        catch (IOException) { await LicenseFileError.UpdateAsync(_ => "Không thể đọc file bản quyền (tối đa 64 KB).", ct); }
        catch (Exception ex) { await DistributionError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask CheckUpdatesAsync(CancellationToken ct = default)
    {
        await DistributionError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await _distribution.CheckForUpdatesAsync(ct).ConfigureAwait(false);
            await ApplyDistributionStatusAsync(await _distribution.GetStatusAsync(ct).ConfigureAwait(false), ct);
        }
        catch (Exception ex) { await DistributionError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask DownloadUpdateAsync(CancellationToken ct = default)
    {
        await DistributionError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var pkg = await _distribution.DownloadVerifiedUpdateAsync(ct).ConfigureAwait(false);
            await VerifiedUpdateText.UpdateAsync(_ => $"Đã xác minh checksum và chữ ký Windows · {pkg.SignerSubject} · {pkg.Size} byte · {pkg.Path}", ct);
            await ApplyDistributionStatusAsync(await _distribution.GetStatusAsync(ct).ConfigureAwait(false), ct);
        }
        catch (Exception ex) { await DistributionError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask DeferUpdateAsync(CancellationToken ct = default)
    {
        await DistributionError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await _distribution.DeferUpdateAsync(DateTimeOffset.UtcNow.AddHours(24), ct).ConfigureAwait(false);
            await ApplyDistributionStatusAsync(await _distribution.GetStatusAsync(ct).ConfigureAwait(false), ct);
        }
        catch (Exception ex) { await DistributionError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask CheckPortalUpdateAsync(CancellationToken ct = default)
    {
        if (_selfUpdate is null || await IsPortalUpdateBusy) return;
        await IsPortalUpdateBusy.SetAsync(true, ct);
        await PortalUpdateError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var urlInput = (await PortalFeedUrlInput ?? string.Empty).Trim();
            await _selfUpdate.SetFeedUrlAsync(urlInput, ct).ConfigureAwait(false);
            var normalizedFeed = await _selfUpdate.GetFeedUrlAsync(ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(normalizedFeed))
            {
                await PortalFeedUrlInput.UpdateAsync(_ => normalizedFeed, ct);
            }

            var result = await _selfUpdate.CheckForUpdateAsync(ct).ConfigureAwait(false);
            _availablePortalRelease = result.LatestRelease;
            await PortalUpdateStatusText.UpdateAsync(_ => result.Message, ct);
            await PortalReleaseNotesText.UpdateAsync(_ => result.LatestRelease?.ReleaseNotes ?? string.Empty, ct);
            await CanInstallPortalUpdate.SetAsync(result.CanInstallNow, ct);
        }
        catch (Exception ex)
        {
            _availablePortalRelease = null;
            await CanInstallPortalUpdate.SetAsync(false, ct);
            await PortalUpdateError.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsPortalUpdateBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask DownloadAndInstallPortalUpdateAsync(CancellationToken ct = default)
    {
        if (_selfUpdate is null || _availablePortalRelease is null || await IsPortalUpdateBusy) return;
        await IsPortalUpdateBusy.SetAsync(true, ct);
        await PortalUpdateError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await PortalUpdateStatusText.UpdateAsync(
                _ => $"Đang tải bản {_availablePortalRelease.Version} (build {_availablePortalRelease.Build})...", ct);
            var progress = new Progress<double>(ratio =>
            {
                var pct = (int)Math.Round(ratio * 100);
                _ = PortalUpdateStatusText.UpdateAsync(
                    _ => $"Đang tải bản {_availablePortalRelease.Version} (build {_availablePortalRelease.Build})... {pct}%",
                    CancellationToken.None);
            });

            var downloaded = await _selfUpdate.DownloadUpdateAsync(_availablePortalRelease, progress, ct).ConfigureAwait(false);
            await PortalUpdateStatusText.UpdateAsync(_ => "Đã xác minh SHA-256. Đang khởi chạy cài đặt...", ct);
            var resultMessage = await _selfUpdate.LaunchInstallAsync(downloaded, ct).ConfigureAwait(false);
            await PortalUpdateStatusText.UpdateAsync(_ => resultMessage, ct);
        }
        catch (Exception ex)
        {
            await PortalUpdateError.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsPortalUpdateBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask ExportSupportBundleAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var bundle = await _diagnostics.ExportBundleAsync(ct).ConfigureAwait(false);
            await BundleFileNameText.UpdateAsync(_ => $"Đã tạo {bundle.FileName}", ct);
            await BundleDetailsText.UpdateAsync(_ => $"{bundle.Path} · {bundle.Size / 1024m:0.0} KB", ct);
            await SetFeedbackAsync($"Đã xuất gói hỗ trợ: {bundle.Path}", isError: false, ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    private static string StateLabel(HardwareTestState state) => state switch
    {
        HardwareTestState.Passed => "Đạt",
        HardwareTestState.Unknown => "Chưa rõ trạng thái",
        HardwareTestState.Failed => "Không đạt",
        _ => "Đang chạy"
    };

    private static string DisplayValue(string primary, string fallback)
        => !string.IsNullOrWhiteSpace(primary) ? primary : (!string.IsNullOrWhiteSpace(fallback) ? fallback : "Chưa đặt");

    private static string PlanLabel(LicenseStatus license)
    {
        if (string.IsNullOrWhiteSpace(license.Edition)) return "Không yêu cầu bản quyền";
        try { return LicensePlans.ByCode(license.Edition).Name; }
        catch (InvalidOperationException) { return license.Edition; }
    }

    private static string LicenseTermLabel(LicenseStatus license) => license.Perpetual
        ? "Mua một lần"
        : string.IsNullOrWhiteSpace(license.Edition) ? "Không giới hạn" : $"còn {license.DaysRemaining} ngày";

    private static string SupportUntilLabel(LicenseStatus license) => license.SupportUntil is { } until
        ? until.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)
        : license.Perpetual ? "Không kèm thời hạn" : "Theo thời hạn license";

    private static string LicenseLabel(LicenseState state) => state switch
    {
        LicenseState.Trial => "Dùng thử",
        LicenseState.Active => "Hoạt động",
        LicenseState.OfflineGrace => "Ngoại tuyến",
        LicenseState.Expired => "Hết hạn",
        _ => "Không hợp lệ"
    };

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
