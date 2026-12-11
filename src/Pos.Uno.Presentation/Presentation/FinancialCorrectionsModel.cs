using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record FinancialCorrectionRow(
    string Id,
    string TimestampFormatted,
    string OrderCode,
    string TypeLabel,
    bool RequiresInvoiceCorrection,
    string Reason,
    string DetailsText,
    string ActorName,
    string ApproverText,
    string AmountFormatted);

public sealed partial record PartialRefundLineRow(
    int Index,
    string ProductId,
    string ProductName,
    int OriginalQuantity,
    int AvailableQuantity,
    decimal UnitPrice,
    string UnitPriceFormatted,
    string QuantityText,
    bool CanSelect);

[ReactiveBindable]
public sealed partial class FinancialCorrectionsModel
{
    private readonly IFinancialCorrectionService _corrections;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    private Order? _loadedOrder;
    private IReadOnlyList<FinancialCorrection> _orderCorrections = [];
    private decimal _remaining;
    private readonly Dictionary<int, int> _quantities = [];

    public FinancialCorrectionsModel(IFinancialCorrectionService corrections, IPosSession auth, ISettingsStore settings)
    {
        _corrections = corrections ?? throw new ArgumentNullException(nameof(corrections));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<bool> CanCreateCorrection => State<bool>.Value(this, () => false);
    public IState<bool> NeedsManagerApproval => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    // KPIs
    public IState<string> TotalAdjustedFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> CashRefundTotalFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<int> OperationCount => State<int>.Value(this, () => 0);

    [Value] public IState<IImmutableList<FinancialCorrectionRow>> Rows => State.Value(this, () => (IImmutableList<FinancialCorrectionRow>)ImmutableList<FinancialCorrectionRow>.Empty);

    // Editor overlay
    public IState<bool> IsEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> OrderCodeInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasLoadedOrder => State<bool>.Value(this, () => false);
    public IState<string> LoadedOrderCode => State<string>.Value(this, () => string.Empty);
    public IState<string> LoadedOrderSummary => State<string>.Value(this, () => string.Empty);
    public IState<string> RemainingFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<bool> CanSubmitEditor => State<bool>.Value(this, () => false);

    public IState<string> CorrectionTypeInput => State<string>.Value(this, () => nameof(FinancialCorrectionType.FullRefund));
    public IState<bool> IsPartialRefund => State<bool>.Value(this, () => false);
    public IState<string> RefundMethodInput => State<string>.Value(this, () => nameof(PaymentMethod.Cash));
    public IState<string> AmountInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ManagerUsernameInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ManagerPasswordInput => State<string>.Value(this, () => string.Empty);

    [Value] public IState<IImmutableList<PartialRefundLineRow>> OrderLines => State.Value(this, () => (IImmutableList<PartialRefundLineRow>)ImmutableList<PartialRefundLineRow>.Empty);

    public IState<string> EditorError => State<string>.Value(this, () => string.Empty);
    public IState<string> AmountError => State<string>.Value(this, () => string.Empty);
    public IState<string> ReasonError => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var features = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(features.FinancialCorrectionsEnabled, ct);
        await CanCreateCorrection.SetAsync(_auth.HasPermission(PosPermission.FinancialCorrect), ct);
        await NeedsManagerApproval.SetAsync(!_auth.HasPermission(PosPermission.FinancialApprove), ct);
        await LoadRowsAsync(ct);
    }

    public async ValueTask LoadRowsAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var list = await _corrections.SearchAsync(today, today, ct).ConfigureAwait(false);

            await TotalAdjustedFormatted.UpdateAsync(_ => Money.Format(list.Sum(x => x.Amount)), ct);
            await CashRefundTotalFormatted.UpdateAsync(_ => Money.Format(list.Where(x => x.RefundMethod == PaymentMethod.Cash).Sum(x => x.Amount)), ct);
            await OperationCount.SetAsync(list.Count, ct);

            await Rows.UpdateAsync(_ => list.Select(r => new FinancialCorrectionRow(
                r.Id,
                r.CreatedAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture),
                r.OrderCode,
                TypeLabel(r.Type),
                r.RequiresInvoiceCorrection,
                r.Reason,
                $"{PaymentLabel(r.RefundMethod)} · {r.Lines.Sum(x => x.Quantity)} món",
                r.ActorName,
                r.ApprovedByName ?? "Tự phê duyệt theo quyền",
                $"-{Money.Format(r.Amount)}")).ToImmutableList(), ct);
        }
        catch (Exception ex)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask OpenEditorAsync(CancellationToken ct = default)
    {
        await ResetEditorAsync(ct);
        await IsEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseEditorAsync(CancellationToken ct = default)
    {
        await ResetEditorAsync(ct);
        await IsEditorOpen.SetAsync(false, ct);
    }

    public async ValueTask LoadOrderAsync(CancellationToken ct = default)
    {
        await EditorError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var code = (await OrderCodeInput ?? string.Empty).Trim();
            _orderCorrections = await _corrections.ByOrderAsync(code, ct).ConfigureAwait(false);
            _loadedOrder = await _corrections.FindOrderAsync(code, ct).ConfigureAwait(false);
            if (_loadedOrder is null)
                throw new InvalidOperationException("Không tìm thấy đơn hàng.");

            _remaining = _loadedOrder.Total - _orderCorrections.Sum(x => x.Amount);
            _quantities.Clear();
            for (var i = 0; i < _loadedOrder.Items.Count; i++)
                _quantities[i] = 0;

            await HasLoadedOrder.SetAsync(true, ct);
            await LoadedOrderCode.UpdateAsync(_ => _loadedOrder.Code, ct);
            await LoadedOrderSummary.UpdateAsync(_ => $"{_loadedOrder.PlacedAt.ToLocalTime():dd/MM/yyyy HH:mm} · {_loadedOrder.CashierName}", ct);
            await RemainingFormatted.UpdateAsync(_ => Money.Format(_remaining), ct);
            await CanSubmitEditor.SetAsync(_remaining > 0m, ct);
            await SetCorrectionTypeAsync(nameof(FinancialCorrectionType.FullRefund), ct);
            await RefreshOrderLinesAsync(ct);
        }
        catch (Exception ex)
        {
            _loadedOrder = null;
            _orderCorrections = [];
            _remaining = 0m;
            await HasLoadedOrder.SetAsync(false, ct);
            await CanSubmitEditor.SetAsync(false, ct);
            await OrderLines.UpdateAsync(_ => ImmutableList<PartialRefundLineRow>.Empty, ct);
            await EditorError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask SetCorrectionTypeAsync(string typeText, CancellationToken ct = default)
    {
        if (!Enum.TryParse<FinancialCorrectionType>(typeText, out var type))
            type = FinancialCorrectionType.FullRefund;

        await CorrectionTypeInput.UpdateAsync(_ => type.ToString(), ct);
        await IsPartialRefund.SetAsync(type == FinancialCorrectionType.PartialRefund, ct);
        await AmountError.UpdateAsync(_ => string.Empty, ct);

        var amount = type == FinancialCorrectionType.PartialRefund ? ComputeSelectedAmount() : _remaining;
        await AmountInput.UpdateAsync(_ => amount.ToString(CultureInfo.InvariantCulture), ct);
    }

    public async ValueTask SetRefundMethodAsync(string methodText, CancellationToken ct = default)
    {
        if (Enum.TryParse<PaymentMethod>(methodText, out var method))
            await RefundMethodInput.UpdateAsync(_ => method.ToString(), ct);
    }

    public async ValueTask SetLineQuantityAsync(int index, string quantityText, CancellationToken ct = default)
    {
        var max = AvailableQuantity(index);
        _quantities[index] = int.TryParse(quantityText, CultureInfo.InvariantCulture, out var parsed)
            ? Math.Clamp(parsed, 0, max)
            : 0;
        await AmountInput.UpdateAsync(_ => ComputeSelectedAmount().ToString(CultureInfo.InvariantCulture), ct);
        await AmountError.UpdateAsync(_ => string.Empty, ct);
        await RefreshOrderLinesAsync(ct);
    }

    public async ValueTask ApplyAsync(CancellationToken ct = default)
    {
        if (_loadedOrder is null) return;
        await EditorError.UpdateAsync(_ => string.Empty, ct);
        await AmountError.UpdateAsync(_ => string.Empty, ct);
        await ReasonError.UpdateAsync(_ => string.Empty, ct);

        var reason = await ReasonInput ?? string.Empty;
        var amountText = await AmountInput ?? string.Empty;
        decimal amount = 0m;
        decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);

        var hasError = false;
        if (string.IsNullOrWhiteSpace(reason))
        {
            await ReasonError.UpdateAsync(_ => "Lý do hủy/hoàn tiền là bắt buộc.", ct);
            hasError = true;
        }
        if (amount <= 0m || amount > _remaining)
        {
            await AmountError.UpdateAsync(_ => "Số tiền hoàn phải lớn hơn 0 và không vượt số tiền còn có thể hoàn.", ct);
            hasError = true;
        }
        if (hasError) return;

        try
        {
            Enum.TryParse<FinancialCorrectionType>(await CorrectionTypeInput, out var type);
            Enum.TryParse<PaymentMethod>(await RefundMethodInput, out var method);
            var lines = _loadedOrder is null
                ? []
                : _quantities.Where(x => x.Value > 0)
                    .Select(x => new FinancialCorrectionLine(x.Key, _loadedOrder.Items[x.Key].ProductId, _loadedOrder.Items[x.Key].Name, x.Value, 0m))
                    .ToArray();

            var result = await _corrections.CorrectAsync(new FinancialCorrectionRequest(
                _loadedOrder!.Code,
                type,
                amount,
                method,
                lines,
                reason,
                $"ui-correction:{Guid.NewGuid():N}",
                await ManagerUsernameInput,
                await ManagerPasswordInput), ct).ConfigureAwait(false);

            await SetFeedbackAsync($"Đã ghi {TypeLabel(result.Type)} cho {result.OrderCode}: {Money.Format(result.Amount)}.", isError: false, ct);
            await LoadRowsAsync(ct);
            await ResetEditorAsync(ct);
            await IsEditorOpen.SetAsync(false, ct);
        }
        catch (Exception ex)
        {
            if (ex.Message.Contains("Lý do", StringComparison.OrdinalIgnoreCase))
                await ReasonError.UpdateAsync(_ => "Lý do hủy/hoàn tiền là bắt buộc.", ct);
            else if (ex.Message.Contains("Số tiền hoàn", StringComparison.OrdinalIgnoreCase))
                await AmountError.UpdateAsync(_ => "Số tiền hoàn phải lớn hơn 0 và không vượt số tiền còn có thể hoàn.", ct);
            else
                await EditorError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task RefreshOrderLinesAsync(CancellationToken ct)
    {
        if (_loadedOrder is null)
        {
            await OrderLines.UpdateAsync(_ => ImmutableList<PartialRefundLineRow>.Empty, ct);
            return;
        }

        var rows = new List<PartialRefundLineRow>(_loadedOrder.Items.Count);
        for (var i = 0; i < _loadedOrder.Items.Count; i++)
        {
            var item = _loadedOrder.Items[i];
            var avail = AvailableQuantity(i);
            var qty = _quantities.GetValueOrDefault(i, 0);
            rows.Add(new PartialRefundLineRow(
                i,
                item.ProductId,
                item.Name,
                item.Quantity,
                avail,
                item.UnitPrice,
                Money.Format(item.UnitPrice),
                qty.ToString(CultureInfo.InvariantCulture),
                avail > 0));
        }
        await OrderLines.UpdateAsync(_ => rows.ToImmutableList(), ct);
    }

    private async Task ResetEditorAsync(CancellationToken ct)
    {
        _loadedOrder = null;
        _orderCorrections = [];
        _remaining = 0m;
        _quantities.Clear();
        await OrderCodeInput.UpdateAsync(_ => string.Empty, ct);
        await HasLoadedOrder.SetAsync(false, ct);
        await LoadedOrderCode.UpdateAsync(_ => string.Empty, ct);
        await LoadedOrderSummary.UpdateAsync(_ => string.Empty, ct);
        await RemainingFormatted.UpdateAsync(_ => Money.Format(0m), ct);
        await CanSubmitEditor.SetAsync(false, ct);
        await CorrectionTypeInput.UpdateAsync(_ => nameof(FinancialCorrectionType.FullRefund), ct);
        await IsPartialRefund.SetAsync(false, ct);
        await RefundMethodInput.UpdateAsync(_ => nameof(PaymentMethod.Cash), ct);
        await AmountInput.UpdateAsync(_ => string.Empty, ct);
        await ReasonInput.UpdateAsync(_ => string.Empty, ct);
        await ManagerUsernameInput.UpdateAsync(_ => string.Empty, ct);
        await ManagerPasswordInput.UpdateAsync(_ => string.Empty, ct);
        await EditorError.UpdateAsync(_ => string.Empty, ct);
        await AmountError.UpdateAsync(_ => string.Empty, ct);
        await ReasonError.UpdateAsync(_ => string.Empty, ct);
        await OrderLines.UpdateAsync(_ => ImmutableList<PartialRefundLineRow>.Empty, ct);
    }

    private int AvailableQuantity(int index)
        => _loadedOrder is null
            ? 0
            : Math.Max(0, _loadedOrder.Items[index].Quantity - _orderCorrections.SelectMany(x => x.Lines).Where(x => x.OrderLineIndex == index).Sum(x => x.Quantity));

    private decimal ComputeSelectedAmount()
    {
        if (_loadedOrder is null) return 0m;
        var gross = _loadedOrder.Items.Sum(x => x.LineTotal);
        return gross <= 0m
            ? 0m
            : _quantities.Sum(x => decimal.Round(_loadedOrder.Total * _loadedOrder.Items[x.Key].UnitPrice * x.Value / gross, 2, MidpointRounding.AwayFromZero));
    }

    private static string TypeLabel(FinancialCorrectionType type) => type switch
    {
        FinancialCorrectionType.Void => "Hủy giao dịch",
        FinancialCorrectionType.FullRefund => "Hoàn toàn bộ",
        _ => "Hoàn một phần"
    };

    private static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Hoàn tiền mặt",
        PaymentMethod.QrTransfer => "Hoàn QR/chuyển khoản",
        PaymentMethod.Card => "Hoàn thẻ",
        _ => "Hoàn phương thức khác"
    };

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
