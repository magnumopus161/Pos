using System.IO.Compression;
using System.Text;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class HardwareSupportTests
{
    [Fact]
    public async Task Probes_report_success_or_configuration_failure_without_order_mutation()
    {
        using var context = await Context.CreateAsync();
        var service = context.Service(new SuccessfulNetworkProbe());

        var receipt = await service.TestReceiptPrinterAsync();
        var label = await service.TestLabelPrinterAsync();
        var drawer = await service.TestCashDrawerAsync();
        var network = await service.TestNetworkEndpointAsync(new NetworkEndpoint("localhost", 9100));

        Assert.Equal(HardwareProbeStatus.Succeeded, receipt.Status);
        Assert.Equal(HardwareProbeStatus.NotConfigured, label.Status);
        // Cash-drawer support is enabled now, so an unconfigured adapter reports NotConfigured rather than Unsupported.
        Assert.Equal(HardwareProbeStatus.NotConfigured, drawer.Status);
        Assert.Equal(HardwareProbeStatus.Succeeded, network.Status);
        Assert.All(new[] { receipt, label, drawer, network }, result => Assert.Equal(12, result.CorrelationId.Length));
        Assert.Equal(1, context.Receipt.Calls);
        Assert.Equal(0, context.Label.Calls);
        Assert.Empty(await new SqliteOrderStore(context.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Today)));
    }

    [Fact]
    public async Task Timeout_is_safe_retryable_and_persisted_across_service_restart()
    {
        using var context = await Context.CreateAsync();
        var first = context.Service(new CancelledNetworkProbe());
        var timedOut = await first.TestNetworkEndpointAsync(new NetworkEndpoint("test.invalid", 9100));
        var retried = await first.TestNetworkEndpointAsync(new NetworkEndpoint("test.invalid", 9100));

        Assert.Equal(HardwareProbeStatus.TimedOut, timedOut.Status);
        Assert.Equal(HardwareProbeStatus.TimedOut, retried.Status);
        Assert.NotEqual(timedOut.CorrelationId, retried.CorrelationId);

        var restarted = context.Service(new SuccessfulNetworkProbe());
        var recent = await restarted.RecentResultsAsync();
        Assert.Contains(recent, result => result.CorrelationId == timedOut.CorrelationId);
        Assert.Contains(recent, result => result.CorrelationId == retried.CorrelationId);
    }

    [Fact]
    public async Task Diagnostic_bundle_is_allowlisted_redacted_and_rotates_old_logs()
    {
        using var context = await Context.CreateAsync("REAL-SECRET-DO-NOT-EXPORT", "0909123456");
        var logDirectory = Path.Combine(context.Directory, "logs", "support");
        Directory.CreateDirectory(logDirectory);
        for (var index = 0; index < 7; index++)
        {
            var path = Path.Combine(logDirectory, $"support-2020010{index + 1}.log");
            await File.WriteAllTextAsync(path, "old");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-30 - index));
        }
        var oversized = Path.Combine(logDirectory, $"support-{DateTime.Now:yyyyMMdd}.log");
        await File.WriteAllTextAsync(oversized, new string('x', 256 * 1024));
        var service = context.Service(new SuccessfulNetworkProbe());
        var result = await service.TestReceiptPrinterAsync();
        var bundle = await service.ExportDiagnosticsAsync();

        var retainedLogs = Directory.GetFiles(logDirectory, "support-*.log");
        Assert.True(retainedLogs.Length <= 5);
        Assert.Contains(retainedLogs, path => new FileInfo(path).Length >= 256 * 1024);
        using var archive = new ZipArchive(new MemoryStream(bundle.Content), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("manifest.json"));
        Assert.NotNull(archive.GetEntry("system.json"));
        Assert.NotNull(archive.GetEntry("configuration.json"));
        Assert.NotNull(archive.GetEntry("recent-probes.json"));
        var allText = string.Join("\n", archive.Entries.Select(ReadText));
        Assert.DoesNotContain("REAL-SECRET-DO-NOT-EXPORT", allText);
        Assert.DoesNotContain("0909123456", allText);
        Assert.DoesNotContain("test.invalid", allText);
        Assert.Contains(result.CorrelationId, allText);
        Assert.Contains("***:9100", allText);
    }

    [Fact]
    public async Task Unauthorized_wrapper_blocks_probes_and_exports_before_io()
    {
        using var context = await Context.CreateAsync(authenticate: false);
        var inner = context.Service(new SuccessfulNetworkProbe());
        var service = new AuthorizedHardwareSupportService(inner, context.Auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TestReceiptPrinterAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportDiagnosticsAsync());
        Assert.Equal(0, context.Receipt.Calls);
        Assert.False(Directory.Exists(Path.Combine(context.Directory, "logs", "support")));
    }

    private static string ReadText(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private sealed class Context : IDisposable
    {
        public required string Directory { get; init; }
        public required string DatabasePath { get; init; }
        public required AuthSession Auth { get; init; }
        public required TestSettings Settings { get; init; }
        public TestReceiptPrinter Receipt { get; } = new();
        public TestLabelPrinter Label { get; } = new();

        public static async Task<Context> CreateAsync(string secret = "", string phone = "", bool authenticate = true)
        {
            var directory = Path.Combine(Path.GetTempPath(), "pos-hardware-support-" + Guid.NewGuid().ToString("N"));
            DirectoryInfo _ = System.IO.Directory.CreateDirectory(directory);
            var database = Path.Combine(directory, "pos.db3");
            var users = new SqliteUserStore(database);
            var sessions = new SqliteWorkSessionStore(database);
            var auth = new AuthSession(users, sessions, new Pbkdf2PasswordHasher());
            if (authenticate)
            {
                Assert.True((await auth.SetupAdministratorAsync("Admin", "administrator", "StrongPass!1")).Success);
                Assert.True((await auth.LoginAsync("administrator", "StrongPass!1")).Success);
                Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 100_000)).Success);
            }
            return new Context
            {
                Directory = directory,
                DatabasePath = database,
                Auth = auth,
                Settings = new TestSettings(secret, phone)
            };
        }

        public LocalHardwareSupportService Service(INetworkEndpointProbe network) =>
            new(Directory, Settings, Receipt, Label, new DisabledCashDrawer(), network, Auth);

        public void Dispose()
        {
            try { System.IO.Directory.Delete(Directory, true); } catch { }
        }
    }

    private sealed class TestSettings(string secret, string phone) : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<ReceiptInvoiceSettings> GetReceiptInvoiceSettingsAsync() => Task.FromResult(
            ReceiptInvoiceSettings.Default with
            {
                Seller = new SellerSnapshot("Test", Phone: phone),
                Invoice = new EInvoiceConfiguration(SecretReference: secret),
                Printer = new PrinterProfile(AdapterType: PrinterAdapterType.FilePreview)
            });
        public Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync() => Task.FromResult(
            new LabelPrinterSettings(false, "SECRET DEVICE", Host: "test.invalid", Port: 9100));
    }

    private sealed class TestReceiptPrinter : IReceiptPrinter
    {
        public int Calls { get; private set; }
        public Task PrintAsync(Order order) { Calls++; return Task.CompletedTask; }
        public Task<PrinterSendResult> SendAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(PrinterSendResult.Printed());
        }
    }

    private sealed class TestLabelPrinter : ICupLabelPrinter
    {
        public int Calls { get; private set; }
        public Task PrintAsync(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class SuccessfulNetworkProbe : INetworkEndpointProbe
    {
        public Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class CancelledNetworkProbe : INetworkEndpointProbe
    {
        public Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default) =>
            Task.FromCanceled(new CancellationToken(true));
    }
}
