using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record OnlineChoiceItem(string Id, string Label);

public sealed partial record OnlineMappingRow(
    string Id,
    string ChannelKeyText,
    string MappingTargetText,
    string ActiveText);

public sealed partial record OnlineOrderRow(
    string Id,
    string TitleText,
    string MetaText,
    string StatusLabel,
    bool IsNeedsAttention,
    string PosTotalFormatted,
    string PaymentAmountFormatted,
    string PaymentStatusLabel,
    string IssuesText,
    bool HasIssues,
    bool CanReprocess,
    bool CanPrepare,
    bool CanComplete,
    bool CanCancel);

[ReactiveBindable]
public sealed partial class OnlineOrdersModel
{
    private readonly IOnlineOrderWorkflow _workflow;
    private readonly IOnlineOrderStore _store;
    private readonly IProductStore _products;
    private readonly IOptionGroupStore _optionGroups;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    private IReadOnlyList<Product> _rawProducts = [];
    private IReadOnlyList<MenuOptionGroup> _rawOptionGroups = [];
    private string? _cancelOrderId;

    public OnlineOrdersModel(
        IOnlineOrderWorkflow workflow,
        IOnlineOrderStore store,
        IProductStore products,
        IOptionGroupStore optionGroups,
        IPosSession auth,
        ISettingsStore settings)
    {
        _workflow = workflow ?? throw new ArgumentNullException(nameof(workflow));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _optionGroups = optionGroups ?? throw new ArgumentNullException(nameof(optionGroups));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> MappingsSummary => State<string>.Value(this, () => "0 ánh xạ món và tùy chọn theo mã kênh.");
    [Value] public IState<IImmutableList<OnlineMappingRow>> Mappings => State.Value(this, () => (IImmutableList<OnlineMappingRow>)ImmutableList<OnlineMappingRow>.Empty);
    [Value] public IState<IImmutableList<OnlineOrderRow>> Orders => State.Value(this, () => (IImmutableList<OnlineOrderRow>)ImmutableList<OnlineOrderRow>.Empty);
    [Value] public IState<IImmutableList<OnlineChoiceItem>> InternalChoices => State.Value(this, () => (IImmutableList<OnlineChoiceItem>)ImmutableList<OnlineChoiceItem>.Empty);

    // Mapping editor
    public IState<bool> IsMappingOpen => State<bool>.Value(this, () => false);
    public IState<string> MappingChannelInput => State<string>.Value(this, () => "DELIVERY");
    public IState<string> MappingKindInput => State<string>.Value(this, () => nameof(CatalogMappingKind.Product));
    public IState<string> MappingExternalKeyInput => State<string>.Value(this, () => string.Empty);
    public IState<string> MappingInternalIdInput => State<string>.Value(this, () => string.Empty);
    public IState<string> MappingError => State<string>.Value(this, () => string.Empty);

    // Import dialog
    public IState<bool> IsImportOpen => State<bool>.Value(this, () => false);
    public IState<string> ImportChannelInput => State<string>.Value(this, () => "DELIVERY");
    public IState<string> ImportExternalOrderIdInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ImportExternalProductInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ImportQuantityInput => State<string>.Value(this, () => "1");
    public IState<string> ImportExternalOptionsInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> ImportIsPaidInput => State<bool>.Value(this, () => true);
    public IState<string> ImportPaymentAmountInput => State<string>.Value(this, () => "0");
    public IState<string> ImportProviderInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ImportReferenceInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ImportError => State<string>.Value(this, () => string.Empty);

    // Cancel dialog
    public IState<bool> IsCancelOpen => State<bool>.Value(this, () => false);
    public IState<string> CancelReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CancelError => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.OnlineOrdersEnabled, ct);
        _rawProducts = await _products.AllAsync().ConfigureAwait(false);
        _rawOptionGroups = await _optionGroups.AllAsync().ConfigureAwait(false);
        await RefreshInternalChoicesAsync(CatalogMappingKind.Product, ct);
        await ReloadAsync(ct);
    }

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var rawOrders = await _store.OrdersAsync(cancellationToken: ct).ConfigureAwait(false);
            var rawMappings = await _store.MappingsAsync(cancellationToken: ct).ConfigureAwait(false);

            await MappingsSummary.UpdateAsync(_ => $"{rawMappings.Count} ánh xạ món và tùy chọn theo mã kênh.", ct);
            await Mappings.UpdateAsync(_ => rawMappings.Select(m => new OnlineMappingRow(
                m.Id,
                $"{m.ChannelCode} · {m.ExternalKey}",
                $"{(m.Kind == CatalogMappingKind.Product ? "Món" : "Tùy chọn")} → {ResolveInternalName(m)}",
                m.IsActive ? "Đang dùng" : "Tắt")).ToImmutableList(), ct);

            await Orders.UpdateAsync(_ => rawOrders.Select(o => new OnlineOrderRow(
                o.Id,
                $"{o.ChannelCode} · {o.ExternalOrderId}",
                $"{o.OrderCode} · {o.ReceivedAt.ToLocalTime():HH:mm dd/MM} · v{o.Version}",
                StatusLabel(o.Status),
                o.Status == OnlineOrderStatus.NeedsAttention,
                Money.Format(o.PosTotal),
                Money.Format(o.Payment.Amount),
                PaymentLabel(o.Payment.Status),
                string.Join("; ", o.Issues.Select(i => string.IsNullOrWhiteSpace(i.ExternalKey) ? i.Message : $"{i.Message} ({i.ExternalKey})")),
                o.Issues.Count > 0,
                o.Status == OnlineOrderStatus.NeedsAttention,
                o.Status == OnlineOrderStatus.Received,
                o.Status == OnlineOrderStatus.Preparing,
                o.Status is not (OnlineOrderStatus.Completed or OnlineOrderStatus.Cancelled))).ToImmutableList(), ct);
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

    public async ValueTask BeginMappingAsync(CancellationToken ct = default)
    {
        await MappingError.UpdateAsync(_ => string.Empty, ct);
        await MappingExternalKeyInput.UpdateAsync(_ => string.Empty, ct);
        await SetMappingKindAsync(nameof(CatalogMappingKind.Product), ct);
        await IsMappingOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseMappingAsync(CancellationToken ct = default)
        => await IsMappingOpen.SetAsync(false, ct);

    public async ValueTask SetMappingKindAsync(string kindText, CancellationToken ct = default)
    {
        var kind = Enum.TryParse<CatalogMappingKind>(kindText, out var parsed) ? parsed : CatalogMappingKind.Product;
        await MappingKindInput.UpdateAsync(_ => kind.ToString(), ct);
        await RefreshInternalChoicesAsync(kind, ct);
    }

    private async Task RefreshInternalChoicesAsync(CatalogMappingKind kind, CancellationToken ct)
    {
        var list = kind == CatalogMappingKind.Product
            ? _rawProducts.Where(x => !x.IsArchived).Select(x => new OnlineChoiceItem(x.Id, x.Name)).ToList()
            : _rawOptionGroups.SelectMany(g => g.Values.Where(v => !v.IsArchived).Select(v => new OnlineChoiceItem(v.Id, $"{g.Label} · {v.Label}"))).ToList();

        await InternalChoices.UpdateAsync(_ => list.ToImmutableList(), ct);
        await MappingInternalIdInput.UpdateAsync(_ => list.FirstOrDefault()?.Id ?? string.Empty, ct);
    }

    public async ValueTask SaveMappingAsync(CancellationToken ct = default)
    {
        await MappingError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            if (_auth.User is null) throw new UnauthorizedAccessException("Cần đăng nhập.");
            Enum.TryParse<CatalogMappingKind>(await MappingKindInput, out var kind);
            var mapping = new ExternalCatalogMapping(
                string.Empty,
                await MappingChannelInput ?? string.Empty,
                kind,
                await MappingExternalKeyInput ?? string.Empty,
                await MappingInternalIdInput ?? string.Empty);
            await _workflow.SaveMappingAsync(mapping, _auth.User, ct).ConfigureAwait(false);
            await IsMappingOpen.SetAsync(false, ct);
            await SetFeedbackAsync("Đã lưu mapping catalog.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            await MappingError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask BeginImportAsync(CancellationToken ct = default)
    {
        await ImportError.UpdateAsync(_ => string.Empty, ct);
        await ImportExternalOrderIdInput.UpdateAsync(_ => string.Empty, ct);
        await ImportExternalProductInput.UpdateAsync(_ => string.Empty, ct);
        await ImportQuantityInput.UpdateAsync(_ => "1", ct);
        await ImportExternalOptionsInput.UpdateAsync(_ => string.Empty, ct);
        await ImportIsPaidInput.SetAsync(true, ct);
        await ImportPaymentAmountInput.UpdateAsync(_ => "0", ct);
        await ImportProviderInput.UpdateAsync(_ => string.Empty, ct);
        await ImportReferenceInput.UpdateAsync(_ => string.Empty, ct);
        await IsImportOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseImportAsync(CancellationToken ct = default)
        => await IsImportOpen.SetAsync(false, ct);

    public async ValueTask ImportAsync(CancellationToken ct = default)
    {
        await ImportError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var amount = decimal.TryParse(await ImportPaymentAmountInput, CultureInfo.InvariantCulture, out var a) ? a : -1m;
            var quantity = int.TryParse(await ImportQuantityInput, CultureInfo.InvariantCulture, out var q) ? q : 0;
            var options = (await ImportExternalOptionsInput ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => new OnlineOrderOptionInput(x))
                .ToList();
            var isPaid = await ImportIsPaidInput;
            var submission = new OnlineOrderSubmission(
                await ImportChannelInput ?? string.Empty,
                await ImportExternalOrderIdInput ?? string.Empty,
                [new OnlineOrderLineInput(await ImportExternalProductInput ?? string.Empty, quantity, options)],
                new OnlinePaymentSnapshot(
                    isPaid ? OnlinePaymentStatus.ProviderPaid : OnlinePaymentStatus.Unpaid,
                    amount,
                    await ImportProviderInput ?? string.Empty,
                    await ImportReferenceInput ?? string.Empty));

            await _workflow.ImportAsync(submission, ct).ConfigureAwait(false);
            await IsImportOpen.SetAsync(false, ct);
            await SetFeedbackAsync("Đã nhận đơn vào hàng chờ.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            await ImportError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask ReprocessAsync(OnlineOrderRow row, CancellationToken ct = default)
    {
        if (_auth.User is null) return;
        await ActAsync(() => _workflow.ReprocessAsync(row.Id, _auth.User, ct), "Đã kiểm tra lại đơn.", ct);
    }

    public async ValueTask PrepareAsync(OnlineOrderRow row, CancellationToken ct = default)
    {
        if (_auth.User is null) return;
        await ActAsync(() => _workflow.StartPreparingAsync(row.Id, _auth.User, _auth.WorkSession?.Id, ct), "Đã gửi đơn đến bar/bếp.", ct);
    }

    public async ValueTask CompleteAsync(OnlineOrderRow row, CancellationToken ct = default)
    {
        if (_auth.User is null) return;
        if (_auth.WorkSession is null)
        {
            await SetFeedbackAsync("Phải mở ca trước khi hoàn tất đơn.", isError: true, ct);
            return;
        }
        await ActAsync(() => _workflow.CompleteAsync(row.Id, _auth.User, _auth.WorkSession, ct), "Đã hoàn tất đơn online.", ct);
    }

    public async ValueTask BeginCancelAsync(OnlineOrderRow row, CancellationToken ct = default)
    {
        _cancelOrderId = row.Id;
        await CancelReasonInput.UpdateAsync(_ => string.Empty, ct);
        await CancelError.UpdateAsync(_ => string.Empty, ct);
        await IsCancelOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseCancelAsync(CancellationToken ct = default)
    {
        _cancelOrderId = null;
        await IsCancelOpen.SetAsync(false, ct);
    }

    public async ValueTask CancelAsync(CancellationToken ct = default)
    {
        await CancelError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            if (_auth.User is null) throw new UnauthorizedAccessException("Cần đăng nhập.");
            await _workflow.CancelAsync(_cancelOrderId ?? string.Empty, _auth.User, await CancelReasonInput ?? string.Empty, ct).ConfigureAwait(false);
            _cancelOrderId = null;
            await IsCancelOpen.SetAsync(false, ct);
            await SetFeedbackAsync("Đã hủy đơn online.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            await CancelError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task ActAsync(Func<Task<OnlineOrder>> action, string successMessage, CancellationToken ct)
    {
        try
        {
            await action().ConfigureAwait(false);
            await SetFeedbackAsync(successMessage, isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
        {
            await SetFeedbackAsync(ex.Message, isError: true, ct);
            await ReloadAsync(ct);
        }
    }

    private string ResolveInternalName(ExternalCatalogMapping map) => map.Kind == CatalogMappingKind.Product
        ? _rawProducts.FirstOrDefault(x => x.Id == map.InternalId)?.Name ?? map.InternalId
        : _rawOptionGroups.SelectMany(g => g.Values).FirstOrDefault(v => v.Id == map.InternalId)?.Label ?? map.InternalId;

    private static string PaymentLabel(OnlinePaymentStatus value) => value switch
    {
        OnlinePaymentStatus.ProviderPaid => "Provider đã trả",
        OnlinePaymentStatus.CollectOnDelivery => "Thu khi giao",
        _ => "Chưa thanh toán"
    };

    private static string StatusLabel(OnlineOrderStatus value) => value switch
    {
        OnlineOrderStatus.NeedsAttention => "Cần xử lý",
        OnlineOrderStatus.Received => "Đã nhận",
        OnlineOrderStatus.Preparing => "Đang chế biến",
        OnlineOrderStatus.Completed => "Hoàn tất",
        _ => "Đã hủy"
    };

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
