using System.IO.Compression;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pos.Core;
using SQLite;

namespace Pos.Data;

public sealed class RotatingSupportEventLog(string logDirectory) : ISupportEventLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private const int RetainedFiles = 7;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task WriteAsync(string correlationId, string eventName, string state, string safeMessage, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(logDirectory);
            var current = Path.Combine(logDirectory, "support.jsonl");
            if (File.Exists(current) && new FileInfo(current).Length >= MaxBytes) Rotate(current);
            var row = JsonSerializer.Serialize(new { at = DateTimeOffset.Now, correlationId, eventName, state, message = Redact(safeMessage) });
            await File.AppendAllTextAsync(current, row + Environment.NewLine, cancellationToken);
        }
        finally { _gate.Release(); }
    }

    public async Task<string> ReadRedactedAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(logDirectory)) return "";
        var files = Directory.GetFiles(logDirectory, "support*.jsonl").OrderBy(x => x).ToList();
        var content = new List<string>();
        foreach (var file in files) content.Add(Redact(await File.ReadAllTextAsync(file, cancellationToken)));
        return string.Join(Environment.NewLine, content);
    }

    private void Rotate(string current)
    {
        for (var index = RetainedFiles - 1; index >= 1; index--)
        {
            var source = Path.Combine(logDirectory, $"support.{index}.jsonl");
            var target = Path.Combine(logDirectory, $"support.{index + 1}.jsonl");
            if (index == RetainedFiles - 1 && File.Exists(target)) File.Delete(target);
            if (File.Exists(source)) File.Move(source, target, true);
        }
        File.Move(current, Path.Combine(logDirectory, "support.1.jsonl"), true);
    }

    internal static string Redact(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var safe = Regex.Replace(value, "(?i)(password|token|secret|authorization|api[-_]?key)(\\s*[=:]\\s*)[^\\s,;\"]+", "$1$2[REDACTED]");
        safe = Regex.Replace(safe, @"\b[\w.%+-]+@[\w.-]+\.[A-Za-z]{2,}\b", "[REDACTED_EMAIL]");
        safe = Regex.Replace(safe, @"(?<!\d)(?:\+?84|0)\d{8,10}(?!\d)", "[REDACTED_PHONE]");
        return safe.Length <= 200_000 ? safe : safe[^200_000..];
    }
}

public sealed class ProfileReceiptPrinter(string previewFolder, string shopName) : IReceiptPrinter
{
    private readonly FilePreviewReceiptPrinter _preview = new(previewFolder, shopName);
    private readonly WindowsRawReceiptPrinter _windowsRaw = new(new FilePreviewReceiptPrinter(previewFolder, shopName));
    public Task PrintAsync(Order order) => _preview.PrintAsync(order);

    public Task<PrinterSendResult> SendRawAsync(byte[] payload, PrinterProfile profile, string documentName, CancellationToken cancellationToken = default)
    {
        if (profile.AdapterType == PrinterAdapterType.FilePreview)
        {
            return _preview.SendRawAsync(payload, profile, documentName, cancellationToken);
        }

        if (profile.AdapterType == PrinterAdapterType.WindowsRaw)
        {
            return _windowsRaw.SendRawAsync(payload, profile, documentName, cancellationToken);
        }

        if (profile.AdapterType != PrinterAdapterType.Tcp9100)
        {
            return Task.FromResult(PrinterSendResult.Failed("Adapter máy in này chưa nằm trong compatibility matrix đã nghiệm thu."));
        }

        if (Uri.CheckHostName(profile.Host.Trim()) == UriHostNameType.Unknown || profile.Port is < 1 or > 65535)
        {
            return Task.FromResult(PrinterSendResult.Failed("Địa chỉ hoặc cổng máy in hóa đơn không hợp lệ."));
        }

        return SendOverTcpAsync(payload, profile, cancellationToken);
    }

    private static async Task<PrinterSendResult> SendOverTcpAsync(byte[] payload, PrinterProfile profile, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(profile.TimeoutSeconds, 1, 15)));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(profile.Host.Trim(), profile.Port, timeout.Token);
            await client.GetStream().WriteAsync(payload, timeout.Token);
            return PrinterSendResult.Printed();
        }
        catch (OperationCanceledException)
        {
            return PrinterSendResult.Unknown("Hết thời gian chờ; cần kiểm tra máy in trước khi thử lại để tránh in trùng.");
        }
        catch (Exception ex) when (ex is SocketException or IOException)
        {
            return PrinterSendResult.Failed("Không kết nối được máy in: " + ex.Message);
        }
    }

    public async Task<PrinterSendResult> SendAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken = default)
    {
        if (profile.AdapterType == PrinterAdapterType.FilePreview)
            return await _preview.SendAsync(job, snapshot, profile, cancellationToken);
        if (profile.AdapterType == PrinterAdapterType.WindowsRaw)
            return await _windowsRaw.SendAsync(job, snapshot, profile, cancellationToken);
        if (profile.AdapterType != PrinterAdapterType.Tcp9100)
            return PrinterSendResult.Failed("Adapter máy in này chưa nằm trong compatibility matrix đã nghiệm thu.");
        if (Uri.CheckHostName(profile.Host.Trim()) == UriHostNameType.Unknown || profile.Port is < 1 or > 65535)
            return PrinterSendResult.Failed("Địa chỉ hoặc cổng máy in hóa đơn không hợp lệ.");

        if (!WindowsRawReceiptPrinter.TryBuildEscPosPayload(job, snapshot, profile, out var payload, out var error))
            return PrinterSendResult.Failed(error);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(profile.TimeoutSeconds, 1, 15)));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(profile.Host.Trim(), profile.Port, timeout.Token);
            await client.GetStream().WriteAsync(payload, timeout.Token);
            return PrinterSendResult.Printed();
        }
        catch (OperationCanceledException) { return PrinterSendResult.Unknown("Hết thời gian chờ; cần kiểm tra máy in trước khi thử lại để tránh in trùng."); }
        catch (Exception ex) when (ex is SocketException or IOException) { return PrinterSendResult.Failed("Không kết nối được máy in: " + ex.Message); }
    }
}

internal sealed class HardwareUnknownException(string message) : Exception(message);

public sealed class SupportDiagnosticsService(
    string dataDirectory,
    string databasePath,
    AuthSession auth,
    ISettingsStore settings,
    IReceiptPrinter receiptPrinter,
    ICupLabelPrinter labelPrinter,
    ICashDrawer cashDrawer,
    ISupportEventLog eventLog,
    IDistributionService? distribution = null) : ISupportDiagnosticsService
{
    private const int MaxAttempts = 2;

    public Task<HardwareTestResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) => RunAsync(
        HardwareTestKind.ReceiptPrinter,
        async (id, token) =>
        {
            var configuration = await settings.GetReceiptInvoiceSettingsAsync();
            var now = DateTimeOffset.Now;
            var snapshot = new ReceiptSnapshot("TEST-" + id[^8..], now, configuration.Seller, auth.User?.DisplayName ?? "Hỗ trợ", auth.WorkSession?.Id ?? "support",
                [new OrderItem("Phiếu kiểm tra thiết bị", 0m, 1)], 0m, 0m, 0m, 0m, [], 0m, [new ReceiptPaymentLine("Kiểm tra", 0m)], configuration.Footer, configuration.Printer.PaperWidth,
                Note: "Không phải giao dịch bán hàng");
            var job = new PrintJob("test-" + id, snapshot.OrderCode, "hardware-test:" + id, PrintJobReason.Test, PrintJobState.Sending, 1, now, now);
            var result = await receiptPrinter.SendAsync(job, snapshot, configuration.Printer, token);
            if (result.State == PrintJobState.Unknown) throw new HardwareUnknownException(result.SafeMessage);
            if (result.State != PrintJobState.Printed) throw new InvalidOperationException(result.SafeMessage);
        }, cancellationToken);

    public Task<HardwareTestResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => RunAsync(
        HardwareTestKind.LabelPrinter,
        async (id, token) =>
        {
            var configuration = await settings.GetLabelPrinterSettingsAsync();
            await labelPrinter.PrintAsync([new CupLabel("TEST-" + id[^8..], 1, 1, "Tem kiểm tra thiết bị", 1, [], "Không phải đơn bán hàng", "Hỗ trợ", DateTimeOffset.Now)], configuration, token);
        }, cancellationToken);

    public Task<HardwareTestResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => RunAsync(
        HardwareTestKind.CashDrawer,
        async (id, token) =>
        {
            if (!CashDrawerFeature.Enabled) throw new NotSupportedException("Chức năng két tiền chưa được hỗ trợ.");
            var user = auth.User ?? throw new UnauthorizedAccessException("Chưa đăng nhập.");
            var session = auth.WorkSession ?? throw new InvalidOperationException("Cần mở ca để kiểm tra két tiền.");
            var result = await cashDrawer.OpenAsync("TEST-" + id[^8..], user.Id, session.Id, CashDrawerReason.Test, token);
            if (!result.Success) throw new InvalidOperationException(result.Message);
        }, cancellationToken);

    public Task<HardwareTestResult> TestNetworkEndpointAsync(string endpoint, CancellationToken cancellationToken = default) => RunAsync(
        HardwareTestKind.NetworkEndpoint,
        async (_, token) =>
        {
            var target = ParseEndpoint(endpoint);
            using var client = new TcpClient();
            await client.ConnectAsync(target.Host, target.Port, token);
        }, cancellationToken);

    public async Task<SupportBundleResult> ExportBundleAsync(CancellationToken cancellationToken = default)
    {
        RequirePermission();
        var id = Guid.NewGuid().ToString("N");
        var folder = Path.Combine(dataDirectory, "support");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"diagnostics-{DateTimeOffset.Now:yyyyMMdd-HHmmss-fff}.zip");
        var receipt = await settings.GetReceiptInvoiceSettingsAsync();
        var label = await settings.GetLabelPrinterSettingsAsync();
        var distributionStatus = distribution is null ? null : await distribution.GetStatusAsync(cancellationToken);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            await AddJsonAsync(archive, "manifest.json", new
            {
                correlationId = id,
                createdAt = DateTimeOffset.Now,
                application = Assembly.GetEntryAssembly()?.GetName().Name ?? "Pos.App",
                version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown",
                framework = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
                os = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
                database = DatabaseState(),
                distribution = distributionStatus is null ? null : new
                {
                    distributionStatus.ApplicationVersion,
                    distributionStatus.Build,
                    distributionStatus.SchemaVersion,
                    channel = distributionStatus.Update.Channel.ToString(),
                    licenseState = distributionStatus.License.State.ToString(),
                    distributionStatus.License.ValidUntil,
                    updateBuild = distributionStatus.Update.AvailableUpdate?.Build,
                    startupSafety = distributionStatus.StartupSafety.State.ToString()
                }
            }, cancellationToken);
            await AddJsonAsync(archive, "configuration-redacted.json", new
            {
                receiptPrinter = new { receipt.Printer.AdapterType, receipt.Printer.DeviceName, receipt.Printer.Host, receipt.Printer.Port, receipt.Printer.PaperWidth },
                labelPrinter = new { label.Enabled, label.DeviceName, label.Transport, label.Host, label.Port, label.WidthMm, label.HeightMm },
                invoice = new { receipt.Invoice.Mode, receipt.Invoice.Provider, secretReference = string.IsNullOrWhiteSpace(receipt.Invoice.SecretReference) ? "not-configured" : "[REDACTED]" },
                seller = new { receipt.Seller.DisplayName, taxCode = Mask(receipt.Seller.TaxCode) }
            }, cancellationToken);
            var logs = archive.CreateEntry("support-events-redacted.jsonl");
            await using var writer = new StreamWriter(logs.Open());
            await writer.WriteAsync(await eventLog.ReadRedactedAsync(cancellationToken));
        }
        await eventLog.WriteAsync(id, "DiagnosticBundle", "Passed", Path.GetFileName(path), cancellationToken);
        return new(path, Path.GetFileName(path), new FileInfo(path).Length, DateTimeOffset.Now);
    }

    private async Task<HardwareTestResult> RunAsync(HardwareTestKind kind, Func<string, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        RequirePermission();
        var id = Guid.NewGuid().ToString("N");
        var started = DateTimeOffset.Now;
        await eventLog.WriteAsync(id, kind.ToString(), "Running", "Bắt đầu kiểm tra", cancellationToken);
        Exception? failure = null;
        var attempts = 0;
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            try
            {
                attempts = attempt;
                await action(id, timeout.Token);
                var passed = new HardwareTestResult(id, kind, HardwareTestState.Passed, "Kiểm tra thành công.", attempt, started, DateTimeOffset.Now);
                await eventLog.WriteAsync(id, kind.ToString(), "Passed", passed.Message, cancellationToken);
                return passed;
            }
            catch (Exception ex) when (ex is not UnauthorizedAccessException)
            {
                failure = ex;
                if (ex is HardwareUnknownException or OperationCanceledException) break;
                if (attempt < MaxAttempts) await Task.Delay(150, cancellationToken);
            }
        }
        var message = Safe(failure?.Message ?? "Kiểm tra thất bại.");
        var failed = new HardwareTestResult(id, kind, failure is HardwareUnknownException or OperationCanceledException ? HardwareTestState.Unknown : HardwareTestState.Failed, message, attempts, started, DateTimeOffset.Now);
        await eventLog.WriteAsync(id, kind.ToString(), failed.State.ToString(), message, cancellationToken);
        return failed;
    }

    private void RequirePermission()
    {
        if (!auth.HasPermission(PosPermission.SupportDiagnostics)) throw new UnauthorizedAccessException("Tài khoản không có quyền chẩn đoán hỗ trợ.");
    }

    private object DatabaseState()
    {
        try
        {
            using var db = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly);
            return new { exists = true, schemaVersion = db.ExecuteScalar<int>("PRAGMA user_version"), integrity = db.ExecuteScalar<string>("PRAGMA quick_check"), size = new FileInfo(databasePath).Length };
        }
        catch (Exception ex) { return new { exists = File.Exists(databasePath), schemaVersion = -1, integrity = Safe(ex.Message), size = File.Exists(databasePath) ? new FileInfo(databasePath).Length : 0L }; }
    }

    private static (string Host, int Port) ParseEndpoint(string endpoint)
    {
        var value = endpoint.Trim();
        if (value.Length is 0 or > 256 || value.Contains('@')) throw new InvalidOperationException("Endpoint không hợp lệ hoặc chứa thông tin xác thực.");
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "tcp")
            return (uri.Host, uri.IsDefaultPort ? uri.Scheme == "https" ? 443 : 80 : uri.Port);
        var pieces = value.Split(':', 2);
        if (pieces.Length == 2 && Uri.CheckHostName(pieces[0]) != UriHostNameType.Unknown && int.TryParse(pieces[1], out var port) && port is > 0 and <= 65535)
            return (pieces[0], port);
        throw new InvalidOperationException("Nhập endpoint dạng host:port hoặc https://host.");
    }

    private static async Task AddJsonAsync(ZipArchive archive, string name, object value, CancellationToken token)
    {
        await using var stream = archive.CreateEntry(name).Open();
        await JsonSerializer.SerializeAsync(stream, value, new JsonSerializerOptions { WriteIndented = true }, token);
    }
    private static string Mask(string value) => string.IsNullOrWhiteSpace(value) ? "" : value.Length <= 4 ? "****" : "***" + value[^4..];
    private static string Safe(string value) => RotatingSupportEventLog.Redact(value.Length <= 500 ? value : value[..500]);
}
