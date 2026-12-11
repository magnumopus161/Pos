using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record HardwareProbeRow(
    string KindLabel,
    string StatusLabel,
    bool Success,
    string Message,
    string MetaText);

[ReactiveBindable]
public sealed partial class HardwareSupportModel
{
    private readonly IHardwareSupportService _support;
    private readonly ISettingsStore _settings;

    public HardwareSupportModel(IHardwareSupportService support, ISettingsStore settings)
    {
        _support = support ?? throw new ArgumentNullException(nameof(support));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<bool> CashDrawerFeatureEnabled => State<bool>.Value(this, () => CashDrawerFeature.Enabled);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> HostInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PortInput => State<string>.Value(this, () => "9100");
    [Value] public IState<IImmutableList<HardwareProbeRow>> Results => State.Value(this, () => (IImmutableList<HardwareProbeRow>)ImmutableList<HardwareProbeRow>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.HardwareSupportEnabled, ct);
        await CashDrawerFeatureEnabled.SetAsync(CashDrawerFeature.Enabled, ct);
        await LoadRecentAsync(ct);
    }

    public async ValueTask LoadRecentAsync(CancellationToken ct = default)
    {
        try
        {
            var raw = await _support.RecentResultsAsync(ct).ConfigureAwait(false);
            await Results.UpdateAsync(_ => raw.Select(r => new HardwareProbeRow(
                KindLabel(r.Kind),
                StatusLabel(r.Status),
                r.Success,
                r.Message,
                $"{r.StartedAt.ToLocalTime():dd/MM HH:mm:ss} · {r.DurationMilliseconds} ms · {r.CorrelationId}")).ToImmutableList(), ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public ValueTask TestReceiptPrinterAsync(CancellationToken ct = default)
        => RunProbeAsync(() => _support.TestReceiptPrinterAsync(ct), ct);

    public ValueTask TestLabelPrinterAsync(CancellationToken ct = default)
        => RunProbeAsync(() => _support.TestLabelPrinterAsync(ct), ct);

    public ValueTask TestCashDrawerAsync(CancellationToken ct = default)
        => RunProbeAsync(() => _support.TestCashDrawerAsync(ct), ct);

    public async ValueTask TestNetworkEndpointAsync(CancellationToken ct = default)
    {
        if (!int.TryParse(await PortInput, CultureInfo.InvariantCulture, out var port))
        {
            await SetFeedbackAsync("Cổng kiểm tra phải là số từ 1 đến 65535.", isError: true, ct);
            return;
        }
        var host = await HostInput ?? string.Empty;
        await RunProbeAsync(() => _support.TestNetworkEndpointAsync(new NetworkEndpoint(host, port), ct), ct);
    }

    private async ValueTask RunProbeAsync(Func<Task<HardwareProbeResult>> action, CancellationToken ct)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var result = await action().ConfigureAwait(false);
            await SetFeedbackAsync($"{result.Message} Mã đối chiếu: {result.CorrelationId}.", isError: !result.Success, ct);
            await LoadRecentAsync(ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex is UnauthorizedAccessException ? ex.Message : "Không thể thực hiện kiểm tra. Hãy thử lại hoặc liên hệ hỗ trợ.", isError: true, ct);
        }
        finally { await IsBusy.SetAsync(false, ct); }
    }

    public async Task<DiagnosticBundle> ExportDiagnosticsBundleAsync(CancellationToken ct = default)
        => await _support.ExportDiagnosticsAsync(ct).ConfigureAwait(false);

    private static string KindLabel(HardwareProbeKind kind) => kind switch
    {
        HardwareProbeKind.ReceiptPrinter => "Máy in hóa đơn",
        HardwareProbeKind.LabelPrinter => "Máy in tem",
        HardwareProbeKind.CashDrawer => "Két tiền",
        _ => "Điểm mạng TCP"
    };

    private static string StatusLabel(HardwareProbeStatus status) => status switch
    {
        HardwareProbeStatus.Succeeded => "Thành công",
        HardwareProbeStatus.NotConfigured => "Chưa cấu hình",
        HardwareProbeStatus.TimedOut => "Hết thời gian",
        HardwareProbeStatus.Unsupported => "Không hỗ trợ",
        _ => "Thất bại"
    };

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
