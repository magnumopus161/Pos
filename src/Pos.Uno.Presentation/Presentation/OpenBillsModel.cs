using System.Collections.Immutable;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record OpenBillSummaryItem(
    string Id,
    string OrderCode,
    string ServiceLabel,
    int ItemCount,
    decimal Total,
    string TotalFormatted,
    OpenBillState State,
    string StateLabel,
    bool IsLocked,
    OpenBill? Bill)
{
    public static OpenBillSummaryItem Empty { get; } = new(
        string.Empty,
        string.Empty,
        string.Empty,
        0,
        0m,
        Money.Format(0m),
        OpenBillState.Open,
        string.Empty,
        false,
        null);
}

public sealed partial record OpenBillChoiceItem(string Id, string Label);

public sealed partial record OpenBillSplitLineInput(
    int Index,
    string ProductName,
    int MaxQuantity,
    string UnitPriceFormatted,
    string Details,
    string QuantityText);

[ReactiveBindable]
public sealed partial class OpenBillsModel : IDisposable
{
    private readonly IOpenBillStore _bills;
    private readonly ISalesBillWorkspace _workspace;
    private readonly IDiningTableStore _tables;
    private readonly CartMvuxBridge _cartBridge;
    private readonly IWaiterWorkflow? _waiterWorkflow;
    private readonly NavigationCoordinator? _navigation;

    private IReadOnlyList<OpenBill> _rawBills = [];
    private IReadOnlyList<DiningTable> _rawTables = [];
    private OpenBill? _selected;
    private string[] _quantities = [];
    private BillSplitResult? _preview;
    private Dictionary<int, int>? _previewQuantities;

    public OpenBillsModel(
        IOpenBillStore bills,
        ISalesBillWorkspace workspace,
        IDiningTableStore tables,
        CartMvuxBridge cartBridge,
        IWaiterWorkflow? waiterWorkflow = null,
        NavigationCoordinator? navigation = null)
    {
        _bills = bills ?? throw new ArgumentNullException(nameof(bills));
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        _tables = tables ?? throw new ArgumentNullException(nameof(tables));
        _cartBridge = cartBridge ?? throw new ArgumentNullException(nameof(cartBridge));
        _waiterWorkflow = waiterWorkflow;
        _navigation = navigation;

        if (_waiterWorkflow is not null)
            _waiterWorkflow.BillsChanged += OnWaiterBillsChanged;
    }

    [Value]
    public IState<IImmutableList<OpenBillSummaryItem>> Bills => State.Value(this, () => (IImmutableList<OpenBillSummaryItem>)ImmutableList<OpenBillSummaryItem>.Empty);

    [Value]
    public IState<OpenBillSummaryItem> SelectedBill => State.Value(this, () => OpenBillSummaryItem.Empty);

    public IState<bool> HasSelectedBill => State.Value(this, () => false);
    public IState<bool> HasBills => State.Value(this, () => false);

    [Value]
    public IState<IImmutableList<OpenBillChoiceItem>> TransferTableChoices => State.Value(this, () => (IImmutableList<OpenBillChoiceItem>)ImmutableList<OpenBillChoiceItem>.Empty);

    [Value]
    public IState<IImmutableList<OpenBillChoiceItem>> MergeBillChoices => State.Value(this, () => (IImmutableList<OpenBillChoiceItem>)ImmutableList<OpenBillChoiceItem>.Empty);

    [Value]
    public IState<IImmutableList<OpenBillSplitLineInput>> SplitLines => State.Value(this, () => (IImmutableList<OpenBillSplitLineInput>)ImmutableList<OpenBillSplitLineInput>.Empty);

    public IState<string> SelectedTransferTableId => State.Value(this, () => "none");
    public IState<string> SelectedMergeTargetId => State.Value(this, () => "none");
    public IState<string> PreviewSummary => State.Value(this, () => string.Empty);
    public IState<bool> HasPreview => State.Value(this, () => false);
    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> IsBusy => State.Value(this, () => false);
    public IState<bool> CanSwitch => State.Value(this, () => false);
    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default)
        => ReloadInternalAsync(userInitiated: false, ct);

    public ValueTask ReloadAndSaveAsync(CancellationToken ct = default)
        => ReloadInternalAsync(userInitiated: true, ct);

    private async ValueTask ReloadInternalAsync(bool userInitiated, CancellationToken ct)
    {
        if (await IsBusy.Value(ct)) return;
        await IsBusy.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        if (userInitiated)
            await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        await CanSwitch.SetAsync(false, ct);

        try
        {
            var trackedId = _cartBridge.Cart.OpenBillId ?? _cartBridge.Cart.OrderCode;
            var tracked = trackedId is null ? null : await _bills.FindAsync(trackedId);
            OpenBill? saved = null;
            if (tracked?.State == OpenBillState.PaymentInProgress)
                _cartBridge.TrackBill(tracked);
            else
                saved = await _workspace.SaveCurrentAsync();

            _cartBridge.NotifyChanged();
            await RefreshAsync(ct);
            await CanSwitch.SetAsync(true, ct);

            if (userInitiated)
            {
                await StatusMessage.UpdateAsync(_ => saved is null
                    ? "Đã làm mới danh sách bill."
                    : $"Đã lưu bill {saved.OrderCode} và làm mới danh sách.", ct);
            }
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
            try { await RefreshAsync(ct); }
            catch { /* Keep original actionable error */ }
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask SelectBillAsync(string billId, CancellationToken ct = default)
    {
        var found = _rawBills.FirstOrDefault(b => b.Id == billId);
        if (found is null) return;
        _selected = found;
        await UpdateSelectionStatesAsync(found, ct);
    }

    public async ValueTask SetTransferTableIdAsync(string tableId, CancellationToken ct = default)
    {
        await SelectedTransferTableId.UpdateAsync(_ => string.IsNullOrWhiteSpace(tableId) ? "none" : tableId, ct);
    }

    public async ValueTask SetMergeTargetIdAsync(string billId, CancellationToken ct = default)
    {
        await SelectedMergeTargetId.UpdateAsync(_ => string.IsNullOrWhiteSpace(billId) ? "none" : billId, ct);
    }

    public async ValueTask UpdateSplitQuantityAsync(int index, string quantityText, CancellationToken ct = default)
    {
        if (index < 0 || index >= _quantities.Length) return;
        _quantities[index] = quantityText;
        await PublishSplitLinesAsync(ct);
    }

    public async ValueTask PreviewSplitAsync(CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct) || !(await CanSwitch.Value(ct)) || _selected is null) return;
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        _preview = null;
        await HasPreview.SetAsync(false, ct);
        await PreviewSummary.UpdateAsync(_ => string.Empty, ct);

        try
        {
            _previewQuantities = ParseQuantities();
            _preview = BillOperations.Split(_selected, _previewQuantities, "BILL-MỚI");
            var summary = $"Bill gốc: {Money.Format(_preview.Source.RestoreCart().Total)} · Bill mới: {Money.Format(_preview.Target.RestoreCart().Total)}. Bill mới là mang đi; có thể chuyển đến bàn trống sau đó.";
            await PreviewSummary.UpdateAsync(_ => summary, ct);
            await HasPreview.SetAsync(true, ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public Task SplitAsync(CancellationToken ct = default) => ExecuteAsync(async () =>
    {
        if (_selected is null) throw new InvalidOperationException("Chưa chọn bill.");
        var quantities = ParseQuantities();
        if (_previewQuantities is null || quantities.Any(pair => _previewQuantities.GetValueOrDefault(pair.Key) != pair.Value))
            throw new InvalidOperationException("Số lượng đã thay đổi. Hãy xem trước lại.");
        var result = await _bills.SplitAsync(Revision(_selected), quantities, "session");
        _selected = result.Source;
        return result.Source;
    }, "Đã tách bill và lưu cả hai bill.", ct);

    public Task MergeAsync(CancellationToken ct = default) => ExecuteAsync(async () =>
    {
        if (_selected is null) throw new InvalidOperationException("Chưa chọn bill.");
        var targetId = await SelectedMergeTargetId.Value(ct) ?? "none";
        var target = _rawBills.FirstOrDefault(bill => bill.Id == targetId)
            ?? throw new InvalidOperationException("Vui lòng chọn bill đích để gộp.");
        var result = await _bills.MergeAsync(Revision(target), [Revision(_selected)], "session");
        _selected = result;
        return result;
    }, "Đã gộp bill.", ct);

    public Task TransferAsync(CancellationToken ct = default) => ExecuteAsync(async () =>
    {
        if (_selected is null) throw new InvalidOperationException("Chưa chọn bill.");
        var tableId = await SelectedTransferTableId.Value(ct) ?? "none";
        if (string.IsNullOrWhiteSpace(tableId) || tableId == "none")
            throw new InvalidOperationException("Vui lòng chọn bàn trống.");
        return await _bills.TransferAsync(Revision(_selected), tableId, "session");
    }, "Đã chuyển bàn.", ct);

    public Task UnlockAsync(CancellationToken ct = default) => ExecuteAsync(async () =>
    {
        if (_selected is null) throw new InvalidOperationException("Chưa chọn bill.");
        return await _bills.ReleasePaymentAsync(Revision(_selected), "session");
    }, "Đã hủy phiên chưa có giao dịch. Có thể sửa bill.", ct);

    public async ValueTask OpenSelectedAsync(CancellationToken ct = default)
    {
        if (_selected is null || await IsBusy.Value(ct) || !(await CanSwitch.Value(ct))) return;
        _cartBridge.LoadBill(_selected);
        if (_navigation is not null)
        {
            await _navigation.ResolveAndNavigateAsync(_selected.State == OpenBillState.Open ? "/" : "/checkout");
        }
    }

    public async ValueTask CreateNewBillAsync(CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct) || !(await CanSwitch.Value(ct))) return;
        _cartBridge.Clear();
        if (_navigation is not null)
            await _navigation.ResolveAndNavigateAsync("/");
    }

    private async Task ExecuteAsync(Func<Task<OpenBill>> operation, string message, CancellationToken ct)
    {
        if (await IsBusy.Value(ct) || !(await CanSwitch.Value(ct))) return;
        await IsBusy.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);

        try
        {
            var result = await operation();
            _cartBridge.LoadBill(result);
            _selected = result;
            await RefreshAsync(ct);
            await StatusMessage.UpdateAsync(_ => message, ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    private async Task RefreshAsync(CancellationToken ct)
    {
        _rawBills = await _bills.ActiveAsync();
        _rawTables = await _tables.TablesAsync();

        var summaries = _rawBills.Select(ToSummaryItem).ToImmutableList();
        await Bills.UpdateAsync(_ => summaries, ct);
        await HasBills.SetAsync(summaries.Count > 0, ct);

        var selected = _rawBills.FirstOrDefault(bill => bill.Id == _selected?.Id) ?? _rawBills.FirstOrDefault();
        _selected = selected;
        await UpdateSelectionStatesAsync(selected, ct);
    }

    private async Task UpdateSelectionStatesAsync(OpenBill? selected, CancellationToken ct)
    {
        _preview = null;
        _previewQuantities = null;
        await HasPreview.SetAsync(false, ct);
        await PreviewSummary.UpdateAsync(_ => string.Empty, ct);
        await SelectedTransferTableId.UpdateAsync(_ => "none", ct);
        await SelectedMergeTargetId.UpdateAsync(_ => "none", ct);

        if (selected is null)
        {
            _quantities = [];
            await SelectedBill.UpdateAsync(_ => OpenBillSummaryItem.Empty, ct);
            await HasSelectedBill.SetAsync(false, ct);
            await TransferTableChoices.UpdateAsync(_ => ImmutableList<OpenBillChoiceItem>.Empty, ct);
            await MergeBillChoices.UpdateAsync(_ => ImmutableList<OpenBillChoiceItem>.Empty, ct);
            await SplitLines.UpdateAsync(_ => ImmutableList<OpenBillSplitLineInput>.Empty, ct);
            return;
        }

        var cart = selected.RestoreCart();
        _quantities = Enumerable.Repeat("0", cart.Lines.Count).ToArray();
        await SelectedBill.UpdateAsync(_ => ToSummaryItem(selected), ct);
        await HasSelectedBill.SetAsync(true, ct);

        var tableChoices = new[] { new OpenBillChoiceItem("none", "Chọn bàn") }
            .Concat(_rawTables.Where(item => item.Status == DiningTableStatus.Available)
                .Select(item => new OpenBillChoiceItem(item.Id, item.Name)))
            .ToImmutableList();
        await TransferTableChoices.UpdateAsync(_ => tableChoices, ct);

        var mergeChoices = new[] { new OpenBillChoiceItem("none", "Chọn bill đích") }
            .Concat(_rawBills.Where(item => item.Id != selected.Id && item.State == OpenBillState.Open)
                .Select(item => new OpenBillChoiceItem(item.Id, $"{item.OrderCode} · {ServiceModes.Label(item.RestoreCart())}")))
            .ToImmutableList();
        await MergeBillChoices.UpdateAsync(_ => mergeChoices, ct);

        await PublishSplitLinesAsync(ct);
    }

    private async Task PublishSplitLinesAsync(CancellationToken ct)
    {
        if (_selected is null)
        {
            await SplitLines.UpdateAsync(_ => ImmutableList<OpenBillSplitLineInput>.Empty, ct);
            return;
        }

        var cart = _selected.RestoreCart();
        var items = new List<OpenBillSplitLineInput>(cart.Lines.Count);
        for (var i = 0; i < cart.Lines.Count; i++)
        {
            var line = cart.Lines[i];
            var opt = string.Join(" · ", line.SelectedOptions.Select(o => o.ValueLabel));
            var details = string.IsNullOrWhiteSpace(line.Note) ? opt : string.IsNullOrWhiteSpace(opt) ? line.Note : $"{opt} · {line.Note}";
            items.Add(new OpenBillSplitLineInput(
                i,
                $"{line.Product.Name} · {line.Quantity} × {Money.Format(line.UnitPrice)}",
                line.Quantity,
                Money.Format(line.UnitPrice),
                details,
                i < _quantities.Length ? _quantities[i] : "0"));
        }

        await SplitLines.UpdateAsync(_ => items.ToImmutableList(), ct);
    }

    private Dictionary<int, int> ParseQuantities()
    {
        var dict = new Dictionary<int, int>();
        for (var i = 0; i < _quantities.Length; i++)
        {
            if (!int.TryParse(_quantities[i], out var amount))
                throw new InvalidOperationException("Số lượng phải là số nguyên.");
            dict[i] = amount;
        }

        return dict;
    }

    private static BillRevision Revision(OpenBill bill) => new(bill.Id, bill.Revision);

    private static OpenBillSummaryItem ToSummaryItem(OpenBill bill)
    {
        var cart = bill.RestoreCart();
        var locked = bill.State != OpenBillState.Open;
        return new OpenBillSummaryItem(
            bill.Id,
            bill.OrderCode,
            ServiceModes.Label(cart),
            cart.ItemCount,
            cart.Total,
            Money.Format(cart.Total),
            bill.State,
            locked ? "Khóa thanh toán" : "Đang mở",
            locked,
            bill);
    }

    private void OnWaiterBillsChanged(object? sender, EventArgs e)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                if (await IsBusy.Value(CancellationToken.None)) return;
                await RefreshAsync(CancellationToken.None);
            }
            catch { /* Ignore background refresh races */ }
        });
    }

    public void Dispose()
    {
        if (_waiterWorkflow is not null)
            _waiterWorkflow.BillsChanged -= OnWaiterBillsChanged;
    }
}
