using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SupportDiagnosticsTests
{
    [Fact]
    public void Release_gate_fails_closed_for_skips_manual_evidence_and_dependencies()
    {
        var decision = ReleaseReadinessDecision.Evaluate(new ReleaseGateEvidence(0, 0, 0, 1, true, true, true, true, false, false));
        Assert.False(decision.CanRelease);
        Assert.Contains(decision.Blockers, x => x.Contains("skip"));
        Assert.Contains(decision.Blockers, x => x.Contains("thiết bị"));
        Assert.Contains(decision.Blockers, x => x.Contains("phụ thuộc"));
        Assert.True(ReleaseReadinessDecision.Evaluate(new(0, 0, 0, 0, true, true, true, true, true, true)).CanRelease);
    }

    [Fact]
    public async Task Rotating_log_and_bundle_redact_secrets_and_pii_while_retaining_correlation()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-support-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Admin", "admin", "StrongPass!1")).Success);
            Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
            Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 0)).Success);
            var settings = new SqliteSettingsStore(database);
            await settings.SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings.Default with
            {
                Seller = new SellerSnapshot("Quán", TaxCode: "0123456789"),
                Invoice = new EInvoiceConfiguration(SecretReference: "token=very-secret")
            });
            await settings.SetLabelPrinterSettingsAsync(new LabelPrinterSettings(Enabled: true));
            var protectedDirectory = Path.Combine(root, "protected-credentials");
            Directory.CreateDirectory(protectedDirectory);
            await File.WriteAllTextAsync(Path.Combine(protectedDirectory, "must-not-export.bin"), "protected-credential-payload");
            var logs = new RotatingSupportEventLog(Path.Combine(root, "logs"));
            await logs.WriteAsync("corr-123", "Test", "Failed", "token=abc user@example.com 0912345678");
            var service = new SupportDiagnosticsService(root, database, auth, settings,
                new ProfileReceiptPrinter(Path.Combine(root, "receipts"), "Quán"),
                new ProfileCupLabelPrinter(Path.Combine(root, "labels")), new DisabledCashDrawer(), logs);

            Assert.Equal(HardwareTestState.Passed, (await service.TestReceiptPrinterAsync()).State);
            Assert.Equal(HardwareTestState.Passed, (await service.TestLabelPrinterAsync()).State);
            var bundle = await service.ExportBundleAsync();

            Assert.True(File.Exists(bundle.Path));
            using var archive = ZipFile.OpenRead(bundle.Path);
            var names = archive.Entries.Select(x => x.FullName).ToHashSet();
            Assert.Contains("manifest.json", names);
            Assert.Contains("configuration-redacted.json", names);
            Assert.Contains("support-events-redacted.jsonl", names);
            var text = string.Join("\n", archive.Entries.Select(Read));
            Assert.DoesNotContain("very-secret", text);
            Assert.DoesNotContain("protected-credential-payload", text);
            Assert.DoesNotContain(names, name => name.Contains("protected-credentials", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("user@example.com", text);
            Assert.DoesNotContain("0912345678", text);
            Assert.Contains("corr-123", text);
            Assert.Contains("[REDACTED]", text);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Diagnostics_reject_unauthenticated_access_before_network_or_export()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-support-denied-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var database = Path.Combine(root, "pos.db3");
            var auth = new AuthSession(new SqliteUserStore(database), new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
            var settings = new SqliteSettingsStore(database);
            var logs = new RotatingSupportEventLog(Path.Combine(root, "logs"));
            var service = new SupportDiagnosticsService(root, database, auth, settings,
                new ProfileReceiptPrinter(root, "Test"), new ProfileCupLabelPrinter(root), new DisabledCashDrawer(), logs);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TestNetworkEndpointAsync("127.0.0.1:1"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportBundleAsync());
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    [Fact]
    public async Task Network_test_has_bounded_attempts_and_reports_pass_and_failure()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-network-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var database = Path.Combine(root, "pos.db3");
            var users = new SqliteUserStore(database);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
            await auth.SetupAdministratorAsync("Admin", "admin", "StrongPass!1");
            await auth.LoginAsync("admin", "StrongPass!1");
            var settings = new SqliteSettingsStore(database);
            var logs = new RotatingSupportEventLog(Path.Combine(root, "logs"));
            var service = new SupportDiagnosticsService(root, database, auth, settings,
                new ProfileReceiptPrinter(root, "Test"), new ProfileCupLabelPrinter(root), new DisabledCashDrawer(), logs);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var accept = listener.AcceptTcpClientAsync();
            var passed = await service.TestNetworkEndpointAsync($"127.0.0.1:{port}");
            using var accepted = await accept.WaitAsync(TimeSpan.FromSeconds(5));
            listener.Stop();

            Assert.Equal(HardwareTestState.Passed, passed.State);
            var failed = await service.TestNetworkEndpointAsync("127.0.0.1:1");
            Assert.Equal(HardwareTestState.Failed, failed.State);
            Assert.Equal(2, failed.Attempts);
        }
        finally { try { Directory.Delete(root, true); } catch { } }
    }

    private static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
