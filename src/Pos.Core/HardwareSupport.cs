namespace Pos.Core;

public enum HardwareProbeKind { ReceiptPrinter, LabelPrinter, CashDrawer, NetworkEndpoint }
public enum HardwareProbeStatus { Succeeded, Failed, NotConfigured, TimedOut, Unsupported }

public sealed record NetworkEndpoint(string Host, int Port)
{
    public NetworkEndpoint Validate()
    {
        if (Uri.CheckHostName(Host.Trim()) == UriHostNameType.Unknown || Port is < 1 or > 65535)
            throw new InvalidOperationException("Địa chỉ hoặc cổng kiểm tra không hợp lệ.");
        return this with { Host = Host.Trim() };
    }
}

public sealed record HardwareProbeResult(
    HardwareProbeKind Kind,
    HardwareProbeStatus Status,
    string Message,
    string CorrelationId,
    DateTimeOffset StartedAt,
    long DurationMilliseconds)
{
    public bool Success => Status == HardwareProbeStatus.Succeeded;
}

public sealed record DiagnosticBundle(string FileName, byte[] Content);

public interface IHardwareSupportService
{
    Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default);
    Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default);
    Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default);
    Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default);
    Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default);
}

public interface INetworkEndpointProbe
{
    Task ConnectAsync(NetworkEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken = default);
}
