using System.Diagnostics;
using System.IO.Compression;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;

namespace Pos.Data;

public sealed class TcpNetworkEndpointProbe : INetworkEndpointProbe
{
    public async Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        endpoint = endpoint.Validate();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(timeout);
        using var client = new TcpClient();
        await client.ConnectAsync(endpoint.Host, endpoint.Port, linked.Token);
    }
}

public sealed class LocalHardwareSupportService : IHardwareSupportService
{
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _logDirectory;
    private readonly ISettingsStore _settings;
    private readonly IReceiptPrinter _receiptPrinter;
    private readonly ICupLabelPrinter _labelPrinter;
    private readonly ICashDrawer _cashDrawer;
    private readonly INetworkEndpointProbe _network;
    private readonly AuthSession _auth;
    private readonly SemaphoreSlim _logGate = new(1, 1);

    public LocalHardwareSupportService(string dataDirectory, ISettingsStore settings, IReceiptPrinter receiptPrinter,
        ICupLabelPrinter labelPrinter, ICashDrawer cashDrawer, INetworkEndpointProbe network, AuthSession auth)
    {
        _logDirectory = Path.Combine(dataDirectory, "logs", "support");
        _settings = settings;
        _receiptPrinter = receiptPrinter;
        _labelPrinter = labelPrinter;
        _cashDrawer = cashDrawer;
        _network = network;
        _auth = auth;
    }

    public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) => RunAsync(
        HardwareProbeKind.ReceiptPrinter,
        async token =>
        {
            var settings = await _settings.GetReceiptInvoiceSettingsAsync();
            if (settings.Printer.AdapterType != PrinterAdapterType.FilePreview && _receiptPrinter is FilePreviewReceiptPrinter)
                return (HardwareProbeStatus.Unsupported, "Adapter máy in hóa đơn đã chọn chưa có transport runtime tương ứng.");
            var now = DateTimeOffset.Now;
            var snapshot = new ReceiptSnapshot("TEST-THIET-BI", now, new SellerSnapshot("Beans & Bills"), "Hỗ trợ", "", [],
                0m, 0m, 0m, 0m, [], 0m, [new ReceiptPaymentLine("In thử", 0m)], settings.Footer,
                settings.Printer.PaperWidth, Note: "Bản in kiểm tra thiết bị; không phải hóa đơn bán hàng.");
            var job = new PrintJob("probe-" + Guid.NewGuid().ToString("N"), snapshot.OrderCode,
                "probe:" + Guid.NewGuid().ToString("N"), PrintJobReason.Test, PrintJobState.Queued, 1, now, now);
            var result = await _receiptPrinter.SendAsync(job, snapshot, settings.Printer, token);
            return result.State == PrintJobState.Printed
                ? (HardwareProbeStatus.Succeeded, "Máy in hóa đơn đã nhận bản in kiểm tra.")
                : (HardwareProbeStatus.Failed, "Máy in hóa đơn chưa xác nhận bản in.");
        }, cancellationToken);

    public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => RunAsync(
        HardwareProbeKind.LabelPrinter,
        async token =>
        {
            var settings = await _settings.GetLabelPrinterSettingsAsync();
            if (!settings.Enabled)
                return (HardwareProbeStatus.NotConfigured, "Máy in tem đang tắt hoặc chưa được cấu hình.");
            var now = DateTimeOffset.Now;
            await _labelPrinter.PrintAsync([new CupLabel("TEST-THIET-BI", 1, 1, "Tem kiểm tra", 1, [], "Không phải đơn hàng", ServiceModes.TakeawayLabel, now)], settings, token);
            return (HardwareProbeStatus.Succeeded, "Máy in tem đã nhận tem kiểm tra.");
        }, cancellationToken);

    public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => RunAsync(
        HardwareProbeKind.CashDrawer,
        async token =>
        {
            if (!CashDrawerFeature.Enabled)
                return (HardwareProbeStatus.Unsupported, "Chức năng két tiền chưa được hỗ trợ.");
            if (_auth.User is null || _auth.WorkSession is null)
                return (HardwareProbeStatus.NotConfigured, "Cần đăng nhập và mở ca trước khi thử két tiền.");
            var result = await _cashDrawer.OpenAsync("", _auth.User.Id, _auth.WorkSession.Id, CashDrawerReason.Test, token);
            return result.Success
                ? (HardwareProbeStatus.Succeeded, "Két tiền đã nhận lệnh mở thử.")
                : (result.Code == "NOT_CONFIGURED" ? HardwareProbeStatus.NotConfigured : HardwareProbeStatus.Failed,
                    result.Code == "NOT_CONFIGURED" ? "Két tiền chưa được cấu hình." : "Két tiền chưa xác nhận lệnh mở.");
        }, cancellationToken);

    public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) => RunAsync(
        HardwareProbeKind.NetworkEndpoint,
        async token =>
        {
            await _network.ConnectAsync(endpoint.Validate(), ProbeTimeout, token);
            return (HardwareProbeStatus.Succeeded, "Điểm mạng đã chấp nhận kết nối TCP.");
        }, cancellationToken);

    public async Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_logDirectory)) return [];
        var results = new List<HardwareProbeResult>();
        foreach (var path in Directory.GetFiles(_logDirectory, "support-*.log").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            foreach (var line in (await File.ReadAllLinesAsync(path, cancellationToken)).Reverse())
            {
                try
                {
                    var result = JsonSerializer.Deserialize<HardwareProbeResult>(line, JsonOptions);
                    if (result is not null) results.Add(result);
                }
                catch (JsonException) { }
                if (results.Count == 20) return results;
            }
        }
        return results;
    }

    public async Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default)
    {
        var receipt = await _settings.GetReceiptInvoiceSettingsAsync();
        var label = await _settings.GetLabelPrinterSettingsAsync();
        var files = new Dictionary<string, byte[]>
        {
            ["system.json"] = Json(new
            {
                appVersion = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown",
                schemaVersion = LocalDataProtectionService.CurrentSchemaVersion,
                os = RuntimeInformation.OSDescription,
                architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                exportedAt = DateTimeOffset.Now
            }),
            ["configuration.json"] = Json(new
            {
                receiptPrinter = new { adapter = receipt.Printer.AdapterType.ToString(), receipt.Printer.PaperWidth, receipt.Printer.Copies, receipt.Printer.AutoPrint, receipt.Printer.OpenCashDrawer },
                labelPrinter = new { label.Enabled, transport = label.Transport.ToString(), label.Copies, label.WidthMm, label.HeightMm, endpoint = MaskEndpoint(label.Host, label.Port) },
                cashDrawer = new { adapter = "Runtime adapter; verify status with a bounded probe" }
            }),
            ["recent-probes.json"] = Json(await RecentResultsAsync(cancellationToken))
        };

        if (Directory.Exists(_logDirectory))
            foreach (var path in Directory.GetFiles(_logDirectory, "support-*.log").OrderByDescending(File.GetLastWriteTimeUtc).Take(5))
                files["logs/" + Path.GetFileName(path)] = await File.ReadAllBytesAsync(path, cancellationToken);

        files["manifest.json"] = Json(new
        {
            formatVersion = 1,
            redaction = "allowlist-v1",
            files = files.Select(x => new { path = x.Key, sha256 = Convert.ToHexString(SHA256.HashData(x.Value)).ToLowerInvariant(), length = x.Value.Length }).ToArray()
        });

        await using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
            foreach (var file in files)
            {
                var entry = archive.CreateEntry(file.Key, CompressionLevel.SmallestSize);
                await using var stream = entry.Open();
                await stream.WriteAsync(file.Value, cancellationToken);
            }
        return new DiagnosticBundle($"beans-bills-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.zip", output.ToArray());
    }

    private async Task<HardwareProbeResult> RunAsync(HardwareProbeKind kind,
        Func<CancellationToken, Task<(HardwareProbeStatus Status, string Message)>> operation,
        CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.Now;
        var stopwatch = Stopwatch.StartNew();
        var correlationId = Guid.NewGuid().ToString("N")[..12];
        HardwareProbeStatus status;
        string message;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        linked.CancelAfter(ProbeTimeout);
        try
        {
            (status, message) = await operation(linked.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            status = HardwareProbeStatus.TimedOut;
            message = "Thiết bị không phản hồi trong 5 giây.";
        }
        catch (NotSupportedException)
        {
            status = HardwareProbeStatus.Unsupported;
            message = "Adapter hiện tại không hỗ trợ thao tác kiểm tra này.";
        }
        catch (Exception ex) when (ex is IOException or SocketException or InvalidOperationException or ArgumentException)
        {
            status = HardwareProbeStatus.Failed;
            message = "Không thể hoàn tất kiểm tra thiết bị.";
        }
        var result = new HardwareProbeResult(kind, status, message, correlationId, started, stopwatch.ElapsedMilliseconds);
        await AppendLogAsync(result, cancellationToken);
        return result;
    }

    private async Task AppendLogAsync(HardwareProbeResult result, CancellationToken cancellationToken)
    {
        await _logGate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(_logDirectory);
            RotateLogs();
            await File.AppendAllTextAsync(Path.Combine(_logDirectory, $"support-{DateTime.Now:yyyyMMdd}.log"),
                JsonSerializer.Serialize(result) + Environment.NewLine, Encoding.UTF8, cancellationToken);
        }
        finally { _logGate.Release(); }
    }

    private void RotateLogs()
    {
        var current = Path.Combine(_logDirectory, $"support-{DateTime.Now:yyyyMMdd}.log");
        if (File.Exists(current) && new FileInfo(current).Length >= 256 * 1024)
            File.Move(current, Path.Combine(_logDirectory, $"support-{DateTime.Now:yyyyMMdd-HHmmssfff}.log"));
        var cutoff = DateTime.UtcNow.AddDays(-14);
        foreach (var old in Directory.GetFiles(_logDirectory, "support-*.log").Where(path => File.GetLastWriteTimeUtc(path) < cutoff))
            File.Delete(old);
        foreach (var excess in Directory.GetFiles(_logDirectory, "support-*.log").OrderByDescending(File.GetLastWriteTimeUtc).Skip(5))
            File.Delete(excess);
    }

    private static byte[] Json<T>(T value) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonOptions));
    private static string MaskEndpoint(string host, int port) => string.IsNullOrWhiteSpace(host) ? "Not configured" : $"***:{port}";
}
