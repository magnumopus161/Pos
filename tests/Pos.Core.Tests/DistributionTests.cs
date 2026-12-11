using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Pos.Core;
using Pos.Tests;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class DistributionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-distribution-" + Guid.NewGuid().ToString("N"));
    private readonly string _dbPath;

    public DistributionTests()
    {
        Directory.CreateDirectory(_root);
        _dbPath = Path.Combine(_root, "pos.db3");
    }

    [Fact]
    public async Task Navigation_license_source_preserves_status_and_import_notifications()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var http = new HttpClient(new EnvelopeHandler(null));
        var service = new LocalDistributionService(_root, _dbPath, http, "1.0.0", 1, 1,
            licensePublicKeyPem: signer.ExportSubjectPublicKeyInfoPem(),
            stateProtector: new TestPlatformStateProtector());
        ILicenseStatusSource source = service;
        var notifications = 0;
        void Changed() => notifications++;
        source.LicenseChanged += Changed;
        Assert.Equal((await service.GetStatusAsync()).License.State, (await source.GetLicenseStatusAsync()).State);
        var now = DateTimeOffset.UtcNow;
        var envelope = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("navigation-test", "Standard", now.AddMinutes(-1), now.AddMonths(1)), signer);
        var imported = await service.ImportLicenseAsync(envelope);
        Assert.Equal(1, notifications);
        Assert.Equal(imported.State, (await source.GetLicenseStatusAsync()).State);
        Assert.Equal(imported.CanStartSale, (await source.GetLicenseStatusAsync()).CanStartSale);
        source.LicenseChanged -= Changed;
        await service.ImportLicenseAsync(envelope);
        Assert.Equal(1, notifications);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.GetLicenseStatusAsync(cancelled.Token));
    }

    [Fact]
    public async Task Shell_license_read_does_not_open_payment_database_and_never_blocks_a_handover_profile()
    {
        // An invalid database makes the full update-status path fail. A shell licence
        // read must not touch it. Licence enforcement was removed (owner decision 2026-10-26):
        // a handed-over profile without an entitlement is informational "Active", never blocked.
        await File.WriteAllTextAsync(_dbPath, "not a SQLite database");
        await File.WriteAllTextAsync(Path.Combine(_root, "handover-import.json"), "receipt");
        await File.WriteAllTextAsync(Path.Combine(_root, ".distribution-state-initialized"), "v1");
        await File.WriteAllTextAsync(Path.Combine(_root, ".handover-entitlement-pending"), "pending");
        var original = await File.ReadAllBytesAsync(_dbPath);
        using var http = new HttpClient(new EnvelopeHandler(null));
        var service = new LocalDistributionService(_root, _dbPath, http, "1.0.0", 1, 1,
            stateProtector: new TestPlatformStateProtector());
        ILicenseStatusSource source = service;
        var license = await source.GetLicenseStatusAsync();
        Assert.Equal(LicenseState.Active, license.State);
        Assert.True(license.CanStartSale);
        await Assert.ThrowsAsync<SQLiteException>(() => service.GetStatusAsync());
        Assert.Equal(original, await File.ReadAllBytesAsync(_dbPath));
        Assert.False(File.Exists(Path.Combine(_root, ".handover-entitlement-pending")));
        Assert.True(File.Exists(Path.Combine(_root, "distribution-state.json")));
        Assert.True((await source.GetLicenseStatusAsync()).CanStartSale);
    }

    [Fact]
    public void Shipped_verifier_has_no_test_signing_method() =>
        Assert.Null(typeof(SignedEnvelopeVerifier).GetMethod("SignForTesting"));

    [Fact]
    public void Signed_envelope_rejects_tampering_and_unsupported_algorithms()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var entitlement = new LicenseEntitlement("shop-1", "Standard", DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        var signed = TestSignedEnvelopeSigner.Sign(entitlement, signer);
        var publicKey = signer.ExportSubjectPublicKeyInfoPem();

        Assert.Equal("shop-1", SignedEnvelopeVerifier.Verify<LicenseEntitlement>(signed, publicKey).LicenseId);
        var request = new CertificateRequest("CN=Update verifier", signer, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        Assert.Equal("shop-1", SignedEnvelopeVerifier.Verify<LicenseEntitlement>(signed, certificate.ExportCertificatePem()).LicenseId);
        Assert.Throws<InvalidDataException>(() => SignedEnvelopeVerifier.Verify<LicenseEntitlement>(signed with { Payload = Convert.ToBase64String("tampered"u8) }, publicKey));
        Assert.Throws<InvalidDataException>(() => SignedEnvelopeVerifier.Verify<LicenseEntitlement>(signed with { Algorithm = "none" }, publicKey));
    }

    [Fact]
    public void Upgrade_preflight_creates_verified_backup_and_legacy_copy_preserves_source()
    {
        var legacy = Path.Combine(_root, "legacy");
        var stable = Path.Combine(_root, "stable");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "setting.json"), "preserve-me");
        var legacyDatabase = Path.Combine(legacy, "pos.db3");
        using (var db = new SQLiteConnection(legacyDatabase))
        {
            _ = db.ExecuteScalar<string>("PRAGMA journal_mode=WAL");
            db.Execute("CREATE TABLE proof (Id INTEGER PRIMARY KEY, Value TEXT NOT NULL)");
            db.Execute("INSERT INTO proof (Value) VALUES (?)", "retained-order");
        }
        StartupSafetyGuard.MigrateLegacyData(legacy, stable);
        Assert.Equal("preserve-me", File.ReadAllText(Path.Combine(stable, "setting.json")));
        Assert.True(File.Exists(Path.Combine(legacy, "setting.json")));

        var database = Path.Combine(stable, "pos.db3");
        var status = StartupSafetyGuard.Prepare(stable, database, 1);
        Assert.Equal(StartupSafetyState.Ready, status.State);
        Assert.True(File.Exists(status.BackupPath));
        using var backup = new SQLiteConnection(status.BackupPath!, SQLiteOpenFlags.ReadOnly);
        Assert.Equal("retained-order", backup.ExecuteScalar<string>("SELECT Value FROM proof LIMIT 1"));
    }

    [Fact]
    public async Task Platform_protector_is_used_for_distribution_state_and_missing_key_fails_closed()
    {
        var directory = Path.Combine(_root, "device-state");
        using var http = new HttpClient(new HttpClientHandler());
        var protector = new TestPlatformStateProtector();
        LocalDistributionService Create(IDistributionStateProtector selected) =>
            new(directory, _dbPath, http, "1.0.0", 1, 1, stateProtector: selected);
        await Create(protector).GetStatusAsync();
        var path = Path.Combine(directory, "distribution-state.json");
        Assert.True(File.Exists(path));
        Assert.DoesNotContain("TrialStartedAt", File.ReadAllText(path));
        Assert.NotNull((await Create(protector).GetStatusAsync()).License);
        protector.LoseKey();
        await Assert.ThrowsAsync<InvalidDataException>(() => Create(protector).GetStatusAsync());
        Assert.True(File.Exists(path)); // never reset trial/licence after key loss
    }

    [Fact]
    public async Task Imported_profile_is_never_blocked_and_still_verifies_imported_entitlements()
    {
        var directory = Path.Combine(_root, "imported-shop");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "handover-import.json"), "receipt");
        await File.WriteAllTextAsync(Path.Combine(directory, ".distribution-state-initialized"), "v1");
        await File.WriteAllTextAsync(Path.Combine(directory, ".handover-entitlement-pending"), "receipt-id");
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var http = new HttpClient();
        var protector = new TestPlatformStateProtector();
        LocalDistributionService Create() => new(directory, _dbPath, http, "1.0.0", 1, 1,
            licensePublicKeyPem: signer.ExportSubjectPublicKeyInfoPem(), stateProtector: protector);
        // Licence enforcement removed (owner decision 2026-10-26): no trial clock, never blocked.
        var initial = await Create().GetStatusAsync();
        Assert.Equal(LicenseState.Active, initial.License.State);
        Assert.True(initial.License.CanStartSale);
        Assert.False(File.Exists(Path.Combine(directory, ".handover-entitlement-pending")));
        Assert.Equal(LicenseState.Active, (await Create().GetStatusAsync()).License.State);
        var now = DateTimeOffset.UtcNow;
        using var untrusted = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var foreign = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("untrusted", "Standard", now.AddMinutes(-1), now.AddMonths(1)), untrusted);
        await Assert.ThrowsAsync<InvalidDataException>(() => Create().ImportLicenseAsync(foreign));
        Assert.Equal(LicenseState.Active, (await Create().GetStatusAsync()).License.State);
        // Imported entitlements are still verified and evaluated for display, but never block.
        var expired = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("expired", "Standard", now.AddMonths(-2), now.AddMonths(-1)), signer);
        var expiredStatus = await Create().ImportLicenseAsync(expired);
        Assert.Equal(LicenseState.Expired, expiredStatus.State);
        Assert.True(expiredStatus.CanStartSale);
        var envelope = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("replacement", "Standard", now.AddMinutes(-1), now.AddMonths(1)), signer);
        var replaced = await Create().ImportLicenseAsync(envelope);
        Assert.Equal(LicenseState.Active, replaced.State);
        Assert.True(replaced.CanStartSale);
        File.Delete(Path.Combine(directory, "distribution-state.json"));
        await Assert.ThrowsAsync<InvalidDataException>(() => Create().GetStatusAsync());
    }

    private sealed class TestPlatformStateProtector : IDistributionStateProtector
    {
        private byte[]? _key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        public Task<byte[]> ProtectAsync(byte[] payload, CancellationToken cancellationToken = default) =>
            Task.FromResult(Transform(payload));
        public Task<byte[]> UnprotectAsync(byte[] payload, CancellationToken cancellationToken = default) =>
            Task.FromResult(Transform(payload));
        public void LoseKey() => _key = null;
        private byte[] Transform(byte[] payload)
        {
            var key = _key ?? throw new System.Security.Cryptography.CryptographicException("Missing test key");
            return payload.Select((value, index) => (byte)(value ^ key[index % key.Length])).ToArray();
        }
    }

    [Fact]
    public void Startup_migration_uses_supplied_data_mount_free_space_and_still_blocks_full_mount()
    {
        var data = Path.Combine(_root, "mount-preflight");
        Directory.CreateDirectory(data);
        var database = Path.Combine(data, "pos.db3");
        using (var connection = new SQLiteConnection(database))
            connection.Execute("CREATE TABLE proof (Id INTEGER PRIMARY KEY)");
        Assert.Equal(StartupSafetyState.Blocked,
            StartupSafetyGuard.Prepare(data, database, 1, _ => 0).State);
        Assert.False(Directory.Exists(Path.Combine(data, "backups")));
        var suppliedPath = "";
        var ready = StartupSafetyGuard.Prepare(data, database, 1, path =>
        {
            suppliedPath = path;
            return 512L * 1024 * 1024;
        });
        Assert.Equal(data, suppliedPath);
        Assert.Equal(StartupSafetyState.Ready, ready.State);
        Assert.True(File.Exists(ready.BackupPath));
    }

    [Fact]
    public async Task Signed_update_is_accepted_but_tamper_channel_downgrade_and_pending_payment_fail_closed()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var manifest = new UpdateManifest("2.0.0", 2, ReleaseChannel.Stable, 1,
            "https://updates.example/beans-bills.msix", new string('a', 64), DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1), "Safe update");
        var envelope = TestSignedEnvelopeSigner.Sign(manifest, signer);
        var service = Service(new EnvelopeHandler(envelope), updateKey: signer.ExportSubjectPublicKeyInfoPem());
        await service.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));

        var available = await service.CheckForUpdatesAsync();
        Assert.True(available.CanInstall);
        Assert.Equal(2, available.AvailableUpdate?.Build);
        Assert.Equal(2, (await service.CheckForUpdatesAsync()).AvailableUpdate?.Build);

        var conflictingReplay = Service(new EnvelopeHandler(TestSignedEnvelopeSigner.Sign(
            manifest with { PublishedAt = manifest.PublishedAt.AddMinutes(1), ReleaseNotes = "Conflicting replay" }, signer)),
            updateKey: signer.ExportSubjectPublicKeyInfoPem());
        await Assert.ThrowsAsync<InvalidDataException>(() => conflictingReplay.CheckForUpdatesAsync());

        var orderStore = new SqliteOrderStore(_dbPath);
        await orderStore.SavePaymentSessionAsync(PaymentSession.Create("PENDING-UPDATE", 10_000m, "cashier", "Cashier", "shift"));
        var blocked = await service.GetStatusAsync();
        Assert.True(blocked.Update.HasUnresolvedPayments);
        Assert.False(blocked.Update.CanInstall);

        var wrongChannel = TestSignedEnvelopeSigner.Sign(manifest with { Channel = ReleaseChannel.Pilot, Build = 3 }, signer);
        var rejected = Service(new EnvelopeHandler(wrongChannel), "other-state", signer.ExportSubjectPublicKeyInfoPem());
        await rejected.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await Assert.ThrowsAsync<InvalidDataException>(() => rejected.CheckForUpdatesAsync());

        var unsafeVersion = TestSignedEnvelopeSigner.Sign(manifest with { Version = "../outside", Build = 4 }, signer);
        var unsafeService = Service(new EnvelopeHandler(unsafeVersion), "unsafe-version", signer.ExportSubjectPublicKeyInfoPem());
        await unsafeService.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await Assert.ThrowsAsync<InvalidDataException>(() => unsafeService.CheckForUpdatesAsync());
    }

    [Fact]
    public async Task Verified_update_download_checks_signed_checksum_and_writes_atomically()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var bytes = "signed-msix-payload"u8.ToArray();
        var checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var manifest = new UpdateManifest("2.0.0", 2, ReleaseChannel.Stable, 1,
            "https://updates.example/beans-bills.msix", checksum, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        var handler = new UpdateHandler(TestSignedEnvelopeSigner.Sign(manifest, signer), bytes);
        var service = Service(handler, "download", signer.ExportSubjectPublicKeyInfoPem());
        await service.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await service.CheckForUpdatesAsync();

        var package = await service.DownloadVerifiedUpdateAsync();
        Assert.Equal(checksum, package.Sha256);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(package.Path));
        Assert.False(File.Exists(package.Path + ".partial"));

        var statePath = Path.Combine(_root, "download", "distribution-state.json");
        var stateJson = await File.ReadAllTextAsync(statePath);
        using (var state = JsonDocument.Parse(stateJson))
        {
            var protectedPayload = state.RootElement.GetProperty("ProtectedPayload").GetString()!;
            var replacement = Convert.ToBase64String(RandomNumberGenerator.GetBytes(Convert.FromBase64String(protectedPayload).Length));
            Assert.NotEqual(protectedPayload, replacement);
            await File.WriteAllTextAsync(statePath, JsonSerializer.Serialize(new { ProtectedPayload = replacement }));
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => service.GetStatusAsync());

        var rejected = Service(new UpdateHandler(TestSignedEnvelopeSigner.Sign(manifest with { Build = 3, PackageSha256 = new string('0', 64) }, signer), bytes),
            "bad-download", signer.ExportSubjectPublicKeyInfoPem());
        await rejected.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await rejected.CheckForUpdatesAsync();
        await Assert.ThrowsAsync<InvalidDataException>(() => rejected.DownloadVerifiedUpdateAsync());

        var unsigned = Service(new UpdateHandler(TestSignedEnvelopeSigner.Sign(manifest, signer), bytes),
            "unsigned-download", signer.ExportSubjectPublicKeyInfoPem(), packageVerifier: _ => new(false, Error: "unsigned"));
        await unsigned.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await unsigned.CheckForUpdatesAsync();
        var unsignedError = await Assert.ThrowsAsync<InvalidDataException>(() => unsigned.DownloadVerifiedUpdateAsync());
        Assert.Contains("chữ ký", unsignedError.Message, StringComparison.OrdinalIgnoreCase);

        var wrongPublisher = Service(new UpdateHandler(TestSignedEnvelopeSigner.Sign(manifest, signer), bytes),
            "wrong-publisher", signer.ExportSubjectPublicKeyInfoPem(), packageVerifier: _ => new(true, "CN=Other Publisher"));
        await wrongPublisher.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await wrongPublisher.CheckForUpdatesAsync();
        var publisherError = await Assert.ThrowsAsync<InvalidDataException>(() => wrongPublisher.DownloadVerifiedUpdateAsync());
        Assert.Contains("phát hành", publisherError.Message, StringComparison.OrdinalIgnoreCase);

        var wrongIdentity = Service(new UpdateHandler(TestSignedEnvelopeSigner.Sign(manifest, signer), bytes),
            "wrong-identity", signer.ExportSubjectPublicKeyInfoPem(), packageVerifier: _ => new(true,
                WindowsPackageSignatureVerifier.ExpectedPublisher, "thumbprint", "Other.App", "9.9.9.9"));
        await wrongIdentity.SetSettingsAsync(new(ReleaseChannel.Stable, "https://updates.example/manifest.json"));
        await wrongIdentity.CheckForUpdatesAsync();
        var identityError = await Assert.ThrowsAsync<InvalidDataException>(() => wrongIdentity.DownloadVerifiedUpdateAsync());
        Assert.Contains("Identity", identityError.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Package_identity_reader_supports_msix_and_msixbundle_manifests()
    {
        var msix = Path.Combine(_root, "identity.msix");
        WritePackageManifest(msix, "AppxManifest.xml", "Package", "http://schemas.microsoft.com/appx/manifest/foundation/windows10");
        var bundle = Path.Combine(_root, "identity.msixbundle");
        WritePackageManifest(bundle, "AppxMetadata/AppxBundleManifest.xml", "Bundle", "http://schemas.microsoft.com/appx/2013/bundle");

        foreach (var path in new[] { msix, bundle })
        {
            var identity = WindowsPackageSignatureVerifier.ReadPackageIdentity(path);
            Assert.Equal(WindowsPackageSignatureVerifier.ExpectedIdentity, identity.Name);
            Assert.Equal(WindowsPackageSignatureVerifier.ExpectedPublisher, identity.Publisher);
            Assert.Equal("2.0.0.2", identity.Version);
        }
    }

    [Fact]
    public async Task License_survives_restart_and_offline_grace_never_interrupts_valid_sale_state()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now = DateTimeOffset.UtcNow;
        var envelope = TestSignedEnvelopeSigner.Sign(new LicenseEntitlement("shop-1", "Standard", now.AddDays(-30), now.AddHours(-1), 14), signer);
        var service = Service(new EnvelopeHandler(null), licenseKey: signer.ExportSubjectPublicKeyInfoPem());
        var imported = await service.ImportLicenseAsync(envelope);
        Assert.Equal(LicenseState.OfflineGrace, imported.State);
        Assert.True(imported.CanStartSale);

        var restarted = Service(new EnvelopeHandler(null), licenseKey: signer.ExportSubjectPublicKeyInfoPem());
        var persisted = await restarted.GetStatusAsync();
        Assert.Equal(LicenseState.OfflineGrace, persisted.License.State);
        Assert.True(persisted.License.CanStartSale);
    }

    [Fact]
    public void Local_first_license_plans_keep_low_one_time_pricing_and_no_cloud_module()
    {
        Assert.Equal(["mini", "lite", "standard", "pro-fnb"], LicensePlans.All.Select(plan => plan.Code).ToArray());
        Assert.Equal(690_000, LicensePlans.Mini.OneTimePriceVnd);
        Assert.Equal(2_490_000, LicensePlans.ProFnb.OneTimePriceVnd);
        Assert.True(LicensePlans.ProFnb.IncludesModule(LicenseModules.MultiBranchReports));
        Assert.DoesNotContain(LicensePlans.All.SelectMany(plan => plan.IncludedModules), module => module.Contains("cloud", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Import_license_caches_local_organization_and_license_identity()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now = DateTimeOffset.UtcNow;
        var settings = new SqliteSettingsStore(_dbPath);
        await settings.SetLocalStoreIdentityAsync(new LocalStoreIdentity(
            StoreId: "store-q1", StoreCode: "Q1", StoreName: "Chi nhánh Quận 1", DeviceId: "device-1", DeviceName: "Máy thu ngân 1"));
        var envelope = TestSignedEnvelopeSigner.Sign(new LicenseEntitlement("lic-local", "Standard", now.AddDays(-1), now.AddYears(99),
            CustomerId: "cus-local", OrganizationId: "org-local", OrganizationName: "Quán Local", Perpetual: true), signer);

        var service = Service(new EnvelopeHandler(null), licenseKey: signer.ExportSubjectPublicKeyInfoPem());
        var imported = await service.ImportLicenseAsync(envelope);
        var identity = await settings.GetLocalStoreIdentityAsync();

        Assert.Equal(LicenseState.Active, imported.State);
        Assert.Equal("org-local", identity.OrganizationId);
        Assert.Equal("Quán Local", identity.OrganizationName);
        Assert.Equal("store-q1", identity.StoreId);
        Assert.Equal("device-1", identity.DeviceId);
        Assert.Equal("lic-local", identity.LicenseId);
    }

    [Fact]
    public void Perpetual_license_keeps_sales_enabled_after_support_window()
    {
        var now = DateTimeOffset.Parse("2026-09-11T10:00:00Z");
        var entitlement = new LicenseEntitlement("lic-local", "Standard", now.AddYears(-1), now.AddYears(99),
            OfflineGraceDays: 3650,
            CustomerId: "cus-local",
            OrganizationId: "org-local",
            OrganizationName: "Quán Local",
            Modules: ["sales", "backup", "tables"],
            StoreLimit: 3,
            DeviceLimit: 6,
            SupportUntil: now.AddDays(-1),
            Perpetual: true);

        var status = LicensePolicy.Evaluate(entitlement, now.AddYears(-2), now.AddDays(-2), now, now);

        Assert.Equal(LicenseState.Active, status.State);
        Assert.True(status.CanStartSale);
        Assert.Equal("Standard", status.Edition);
        Assert.True(status.Perpetual);
        Assert.Equal(now.AddDays(-1), status.SupportUntil);
        Assert.Equal(["sales", "backup", "tables"], status.LicensedModules);
        Assert.Equal(3, status.StoreLimit);
        Assert.Equal(6, status.DeviceLimit);
        Assert.Contains("vẫn sử dụng được", status.Message);
    }

    [Fact]
    public async Task Deleting_initialized_distribution_state_does_not_restart_trial()
    {
        var service = Service(new EnvelopeHandler(null), "deleted-state");
        _ = await service.GetStatusAsync();
        File.Delete(Path.Combine(_root, "deleted-state", "distribution-state.json"));

        var restarted = Service(new EnvelopeHandler(null), "deleted-state");
        await Assert.ThrowsAsync<InvalidDataException>(() => restarted.GetStatusAsync());
    }

    [Fact]
    public async Task Distribution_wrapper_rejects_unauthenticated_reads_and_mutations_before_io()
    {
        var authPath = Path.Combine(_root, "auth.db3");
        var auth = new AuthSession(new SqliteUserStore(authPath), new SqliteWorkSessionStore(authPath), new Pbkdf2PasswordHasher());
        var serviceRoot = Path.Combine(_root, "unauthorized");
        var protectedService = new AuthorizedDistributionService(
            new LocalDistributionService(serviceRoot, _dbPath, new HttpClient(new EnvelopeHandler(null)), "1.0.0", 1, 1), auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => protectedService.GetStatusAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => protectedService.SetSettingsAsync(new()));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => protectedService.CheckForUpdatesAsync());
        Assert.False(File.Exists(Path.Combine(serviceRoot, "distribution-state.json")));
    }

    [Fact]
    public void No_entitlement_has_no_trial_clock_and_clock_rollback_never_blocks_a_sale()
    {
        // Licence enforcement removed (owner decision 2026-10-26): there is no trial period.
        var now = DateTimeOffset.Parse("2026-09-09T10:00:00Z");
        var oldInstall = LicensePolicy.Evaluate(null, now.AddDays(-31), null, now, now);
        Assert.Equal(LicenseState.Active, oldInstall.State);
        Assert.True(oldInstall.CanStartSale);
        Assert.Equal("Không yêu cầu bản quyền — tất cả chức năng đang mở.", oldInstall.Message);
        Assert.Equal("", oldInstall.Edition);
        Assert.Empty(oldInstall.LicensedModules);

        // A rolled-back wall clock still evaluates from the last observed instant.
        var rollback = LicensePolicy.Evaluate(null, now.AddDays(-31), null, now, now.AddDays(-20));
        Assert.Equal(LicenseState.Active, rollback.State);
        Assert.True(rollback.CanStartSale);
        Assert.Equal(now, rollback.CheckedAt);
    }

    [Fact]
    public void Subscription_license_expiry_and_grace_are_informational_and_never_block_sales()
    {
        var now = DateTimeOffset.Parse("2026-09-11T10:00:00Z");
        var entitlement = new LicenseEntitlement("sub-1", "Standard", now.AddYears(-1), now.AddDays(-3), 14);
        var inGrace = LicensePolicy.Evaluate(entitlement, now.AddYears(-2), now.AddDays(-1), now, now);
        Assert.Equal(LicenseState.OfflineGrace, inGrace.State);
        Assert.True(inGrace.CanStartSale);

        var pastGrace = new LicenseEntitlement("sub-1", "Standard", now.AddYears(-1), now.AddDays(-20), 14);
        var expired = LicensePolicy.Evaluate(pastGrace, now.AddYears(-2), now.AddDays(-1), now, now);
        Assert.Equal(LicenseState.Expired, expired.State);
        Assert.True(expired.CanStartSale);
        Assert.False(expired.Perpetual);
        Assert.Equal("Standard", expired.Edition);
    }

    [Fact]
    public void Legacy_license_payload_without_local_first_fields_defaults_safely()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var now = DateTimeOffset.Parse("2026-09-11T10:00:00Z");
        var legacyPayload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            LicenseId = "legacy-1",
            Edition = "Standard",
            IssuedAt = now.AddDays(-1),
            ExpiresAt = now.AddDays(30),
            OfflineGraceDays = 14
        });
        var envelope = new SignedEnvelope(Convert.ToBase64String(legacyPayload),
            Convert.ToBase64String(signer.SignData(legacyPayload, HashAlgorithmName.SHA256)));

        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(envelope, signer.ExportSubjectPublicKeyInfoPem());
        Assert.Empty(entitlement.Modules);
        Assert.Equal(1, entitlement.StoreLimit);
        Assert.Equal(1, entitlement.DeviceLimit);
        Assert.False(entitlement.Perpetual);
        Assert.Null(entitlement.SupportUntil);

        var status = LicensePolicy.Evaluate(entitlement, now.AddYears(-2), now, now, now);
        Assert.Equal(LicenseState.Active, status.State);
        Assert.True(status.CanStartSale);
        Assert.Equal("Standard", status.Edition);
        Assert.Equal(1, status.StoreLimit);
        Assert.Empty(status.LicensedModules);
    }

    private static void WritePackageManifest(string path, string entryName, string root, string xmlNamespace)
    {
        using var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        var entry = archive.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open());
        writer.Write($"<{root} xmlns=\"{xmlNamespace}\"><Identity Name=\"BeansAndBills.POS\" Publisher=\"CN=Beans and Bills\" Version=\"2.0.0.2\" /></{root}>");
    }

    private LocalDistributionService Service(
        HttpMessageHandler handler,
        string stateSuffix = "",
        string? updateKey = null,
        string? licenseKey = null,
        Func<string, PackageSignatureVerification>? packageVerifier = null) => new(
        stateSuffix.Length == 0 ? _root : Path.Combine(_root, stateSuffix), _dbPath,
        new HttpClient(handler), "1.0.0", 1, 1, updateKey, licenseKey,
        packageVerifier ?? (_ => new(true, WindowsPackageSignatureVerifier.ExpectedPublisher, "test-thumbprint",
            WindowsPackageSignatureVerifier.ExpectedIdentity, "2.0.0.2")));

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private sealed class UpdateHandler(SignedEnvelope envelope, byte[] package) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri?.AbsolutePath.EndsWith(".msix", StringComparison.Ordinal) == true
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(package), RequestMessage = request }
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(envelope), Encoding.UTF8, "application/json"),
                    RequestMessage = request
                });
    }

    private sealed class EnvelopeHandler(SignedEnvelope? envelope) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(envelope is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(envelope), Encoding.UTF8, "application/json")
                });
    }
}

internal sealed class ExpiredDistributionService : SwitchableDistributionService
{
    public ExpiredDistributionService() => CanStartSale = false;
}

internal class SwitchableDistributionService : IDistributionService
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    private static readonly UpdateStatus NoUpdate = new(ReleaseChannel.Stable, "1.0.0", 1, null, false, false, "Không có cập nhật.", Now);
    public bool CanStartSale { get; set; } = true;
    public LicenseStatus? StatusOverride { get; set; }

    public Task<DistributionSettings> GetSettingsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new DistributionSettings());
    public Task<DistributionStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var state = CanStartSale ? LicenseState.Active : LicenseState.Expired;
        var license = new LicenseStatus(state, Now, Now, 0, state == LicenseState.Active ? "Hoạt động." : "Hết hạn.");
        return Task.FromResult(new DistributionStatus("1.0.0", 1, 1, StatusOverride ?? license, NoUpdate,
            new(StartupSafetyState.Ready, Now, "Sẵn sàng.")));
    }
    public Task SetSettingsAsync(DistributionSettings settings, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<UpdateStatus> CheckForUpdatesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<VerifiedUpdatePackage> DownloadVerifiedUpdateAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LicenseStatus> ImportLicenseAsync(SignedEnvelope envelope, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeferUpdateAsync(DateTimeOffset until, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
