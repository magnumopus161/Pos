using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record CustomerChoiceItem(string Id, string Label);

public sealed partial record CustomerTierRow(
    string Id,
    string Name,
    string OriginalName);

public sealed partial record CustomerRow(
    string Id,
    string DisplayName,
    string Phone,
    string MaskedPhone,
    string TierName,
    string Email,
    string Birthday,
    string Note,
    bool IsActive,
    string StatusLabel);

public sealed partial record CustomerHistoryOrderRow(
    string Code,
    string PlacedAtFormatted,
    int ItemCount,
    string TotalFormatted);

public sealed partial record CustomerLoyaltyEntryRow(
    string Id,
    string SummaryText);

[ReactiveBindable]
public sealed partial class CustomerManagementModel
{
    public const int PageSize = 10;

    private readonly ICustomerStore _customers;
    private readonly ICustomerTierStore _tiers;
    private readonly CustomerPurchaseHistoryService _historyService;
    private readonly ILoyaltyLedgerStore _loyaltyLedger;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    private IReadOnlyList<Customer> _rawCustomers = [];
    private IReadOnlyList<CustomerTier> _rawTiers = [];
    private readonly Dictionary<string, CustomerRow> _draftEdits = new(StringComparer.Ordinal);
    private string? _historyCustomerId;

    private string _search = string.Empty;
    private string _tierFilter = "all";
    private string _statusFilter = "active";
    private int _page = 1;

    public CustomerManagementModel(
        ICustomerStore customers,
        ICustomerTierStore tiers,
        CustomerPurchaseHistoryService historyService,
        ILoyaltyLedgerStore loyaltyLedger,
        IPosSession auth,
        ISettingsStore settings)
    {
        _customers = customers ?? throw new ArgumentNullException(nameof(customers));
        _tiers = tiers ?? throw new ArgumentNullException(nameof(tiers));
        _historyService = historyService ?? throw new ArgumentNullException(nameof(historyService));
        _loyaltyLedger = loyaltyLedger ?? throw new ArgumentNullException(nameof(loyaltyLedger));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> CustomersEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    // Add customer form
    public IState<string> NewNameInput => State<string>.Value(this, () => string.Empty);
    public IState<string> NewPhoneInput => State<string>.Value(this, () => string.Empty);
    public IState<string> NewTierInput => State<string>.Value(this, () => "Thành viên");
    public IState<string> NewTierNameInput => State<string>.Value(this, () => string.Empty);

    // Filter state
    public IState<string> SearchInput => State<string>.Value(this, () => string.Empty);
    public IState<string> TierFilterInput => State<string>.Value(this, () => "all");
    public IState<string> StatusFilterInput => State<string>.Value(this, () => "active");
    public IState<bool> HasFilters => State<bool>.Value(this, () => false);

    // Lists
    [Value] public IState<IImmutableList<CustomerChoiceItem>> TierChoices => State.Value(this, () => (IImmutableList<CustomerChoiceItem>)ImmutableList<CustomerChoiceItem>.Empty);
    [Value] public IState<IImmutableList<CustomerChoiceItem>> TierFilterChoices => State.Value(this, () => (IImmutableList<CustomerChoiceItem>)ImmutableList<CustomerChoiceItem>.Empty);
    [Value] public IState<IImmutableList<CustomerTierRow>> Tiers => State.Value(this, () => (IImmutableList<CustomerTierRow>)ImmutableList<CustomerTierRow>.Empty);
    [Value] public IState<IImmutableList<CustomerRow>> Customers => State.Value(this, () => (IImmutableList<CustomerRow>)ImmutableList<CustomerRow>.Empty);

    public IState<int> TotalFilteredCount => State<int>.Value(this, () => 0);
    public IState<string> SummaryText => State<string>.Value(this, () => "0 hồ sơ phù hợp");
    public IState<string> PageText => State<string>.Value(this, () => "1 / 1");
    public IState<bool> CanPrevPage => State<bool>.Value(this, () => false);
    public IState<bool> CanNextPage => State<bool>.Value(this, () => false);

    // Customer history & loyalty dialog state
    public IState<bool> IsHistoryOpen => State<bool>.Value(this, () => false);
    public IState<string> HistoryCustomerName => State<string>.Value(this, () => string.Empty);
    public IState<string> HistoryCustomerPhone => State<string>.Value(this, () => string.Empty);
    public IState<string> HistoryTotalSpendFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<int> HistoryOrderCount => State<int>.Value(this, () => 0);
    public IState<string> HistoryLastPurchasedText => State<string>.Value(this, () => "Chưa có");
    public IState<string> HistoryError => State<string>.Value(this, () => string.Empty);
    [Value] public IState<IImmutableList<CustomerHistoryOrderRow>> HistoryOrders => State.Value(this, () => (IImmutableList<CustomerHistoryOrderRow>)ImmutableList<CustomerHistoryOrderRow>.Empty);
    [Value] public IState<IImmutableList<CustomerChoiceItem>> HistoryOrderChoices => State.Value(this, () => (IImmutableList<CustomerChoiceItem>)ImmutableList<CustomerChoiceItem>.Empty);
    [Value] public IState<IImmutableList<CustomerLoyaltyEntryRow>> HistoryLoyaltyEntries => State.Value(this, () => (IImmutableList<CustomerLoyaltyEntryRow>)ImmutableList<CustomerLoyaltyEntryRow>.Empty);

    public IState<string> LoyaltyAdjustPointsInput => State<string>.Value(this, () => "0");
    public IState<string> LoyaltyAdjustReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<string> LoyaltyReverseOrderCodeInput => State<string>.Value(this, () => string.Empty);
    public IState<string> LoyaltyReverseReasonInput => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        await ReloadAsync(ct);
    }

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
            await CustomersEnabled.SetAsync(toggles.CustomersEnabled, ct);

            _rawTiers = await _tiers.AllAsync(ct).ConfigureAwait(false);
            _rawCustomers = await _customers.AllAsync(ct).ConfigureAwait(false);
            _draftEdits.Clear();

            var tierChoices = _rawTiers
                .Select(t => t.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .Select(n => new CustomerChoiceItem(n, n))
                .ToList();

            await TierChoices.UpdateAsync(_ => tierChoices.ToImmutableList(), ct);
            await TierFilterChoices.UpdateAsync(_ =>
                new[] { new CustomerChoiceItem("all", "Tất cả hạng") }.Concat(tierChoices).ToImmutableList(), ct);
            await Tiers.UpdateAsync(_ => _rawTiers.Select(t => new CustomerTierRow(t.Id, t.Name, t.Name)).ToImmutableList(), ct);

            var currentNewTier = await NewTierInput ?? string.Empty;
            if (!tierChoices.Any(t => string.Equals(t.Id, currentNewTier, StringComparison.CurrentCultureIgnoreCase)))
                await NewTierInput.UpdateAsync(_ => tierChoices.FirstOrDefault()?.Id ?? "Thành viên", ct);

            await RefreshCustomersAsync(ct);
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

    private async Task RefreshCustomersAsync(CancellationToken ct)
    {
        var normalizedQueryPhone = CustomerPrivacy.NormalizePhone(_search);
        var filtered = _rawCustomers
            .Where(c =>
                (string.IsNullOrWhiteSpace(_search)
                 || c.DisplayName.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase)
                 || (!string.IsNullOrEmpty(normalizedQueryPhone) && c.NormalizedPhone.Contains(normalizedQueryPhone, StringComparison.Ordinal))
                 || c.Email.Contains(_search.Trim(), StringComparison.CurrentCultureIgnoreCase))
                && (_tierFilter == "all" || string.Equals(c.TierName, _tierFilter, StringComparison.CurrentCultureIgnoreCase))
                && (_statusFilter == "all" || (_statusFilter == "active") == (c.Status == CustomerStatus.Active)))
            .ToList();

        var totalPages = Math.Max(1, (int)Math.Ceiling(filtered.Count / (double)PageSize));
        _page = Math.Clamp(_page, 1, totalPages);

        var rows = filtered.Skip((_page - 1) * PageSize).Take(PageSize).Select(c =>
        {
            if (_draftEdits.TryGetValue(c.Id, out var draft))
                return draft;
            return new CustomerRow(
                c.Id,
                c.DisplayName,
                c.NormalizedPhone,
                CustomerPrivacy.MaskPhone(c.NormalizedPhone),
                c.TierName,
                c.Email,
                c.Birthday?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
                c.Note,
                c.Status == CustomerStatus.Active,
                c.Status == CustomerStatus.Active ? "Hoạt động" : "Lưu trữ");
        }).ToImmutableList();

        await Customers.UpdateAsync(_ => rows, ct);
        await TotalFilteredCount.SetAsync(filtered.Count, ct);
        await SummaryText.UpdateAsync(_ => $"{filtered.Count} hồ sơ phù hợp", ct);
        await PageText.UpdateAsync(_ => $"{_page} / {totalPages}", ct);
        await CanPrevPage.SetAsync(_page > 1, ct);
        await CanNextPage.SetAsync(_page < totalPages, ct);
        await HasFilters.SetAsync(!string.IsNullOrWhiteSpace(_search) || _tierFilter != "all" || _statusFilter != "active", ct);
    }

    public async ValueTask ApplyFiltersAsync(string search, string tierFilter, string statusFilter, CancellationToken ct = default)
    {
        _search = search ?? string.Empty;
        _tierFilter = string.IsNullOrWhiteSpace(tierFilter) ? "all" : tierFilter;
        _statusFilter = string.IsNullOrWhiteSpace(statusFilter) ? "active" : statusFilter;
        _page = 1;
        await SearchInput.UpdateAsync(_ => _search, ct);
        await TierFilterInput.UpdateAsync(_ => _tierFilter, ct);
        await StatusFilterInput.UpdateAsync(_ => _statusFilter, ct);
        await RefreshCustomersAsync(ct);
    }

    public async ValueTask ClearFiltersAsync(CancellationToken ct = default)
    {
        await ApplyFiltersAsync(string.Empty, "all", "active", ct);
    }

    public async ValueTask PreviousPageAsync(CancellationToken ct = default)
    {
        if (_page > 1) { _page--; await RefreshCustomersAsync(ct); }
    }

    public async ValueTask NextPageAsync(CancellationToken ct = default)
    {
        _page++;
        await RefreshCustomersAsync(ct);
    }

    public async ValueTask AddCustomerAsync(CancellationToken ct = default)
    {
        try
        {
            var name = (await NewNameInput ?? string.Empty).Trim();
            var phone = await NewPhoneInput ?? string.Empty;
            var tier = await NewTierInput ?? "Thành viên";

            await _customers.SaveAsync(new Customer(string.Empty, phone, name, tier), ct).ConfigureAwait(false);
            await NewNameInput.UpdateAsync(_ => string.Empty, ct);
            await NewPhoneInput.UpdateAsync(_ => string.Empty, ct);
            await SetFeedbackAsync("Đã lưu khách hàng.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask SaveCustomerRowAsync(CustomerRow row, CancellationToken ct = default)
    {
        try
        {
            if (!TryParseOptionalBirthday(row.Birthday, out var birthday))
            {
                await SetFeedbackAsync("Sinh nhật phải có định dạng yyyy-MM-dd.", isError: true, ct);
                return;
            }
            var existing = _rawCustomers.FirstOrDefault(c => c.Id == row.Id);
            await _customers.SaveAsync(new Customer(
                row.Id,
                row.Phone,
                row.DisplayName,
                row.TierName,
                row.IsActive ? CustomerStatus.Active : CustomerStatus.Inactive,
                existing?.CreatedAt ?? default,
                existing?.UpdatedAt ?? default,
                row.Email,
                birthday,
                row.Note), ct).ConfigureAwait(false);

            _draftEdits.Remove(row.Id);
            await SetFeedbackAsync($"Đã cập nhật {row.DisplayName}.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask ArchiveCustomerAsync(CustomerRow row, CancellationToken ct = default)
    {
        try
        {
            await _customers.ArchiveAsync(row.Id, ct).ConfigureAwait(false);
            await SetFeedbackAsync("Đã lưu trữ khách hàng.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask RestoreCustomerAsync(CustomerRow row, CancellationToken ct = default)
    {
        try
        {
            TryParseOptionalBirthday(row.Birthday, out var birthday);
            await _customers.SaveAsync(new Customer(
                row.Id,
                row.Phone,
                row.DisplayName,
                row.TierName,
                CustomerStatus.Active,
                default,
                default,
                row.Email,
                birthday,
                row.Note), ct).ConfigureAwait(false);

            await SetFeedbackAsync($"Đã khôi phục {row.DisplayName}.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask AddTierAsync(CancellationToken ct = default)
    {
        try
        {
            var name = await NewTierNameInput ?? string.Empty;
            await _tiers.SaveAsync(new CustomerTier(string.Empty, name), ct).ConfigureAwait(false);
            await NewTierNameInput.UpdateAsync(_ => string.Empty, ct);
            await SetFeedbackAsync("Đã thêm hạng khách hàng.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask SaveTierAsync(CustomerTierRow tier, CancellationToken ct = default)
    {
        try
        {
            var newName = tier.Name.Trim();
            await _tiers.SaveAsync(new CustomerTier(tier.Id, newName), ct).ConfigureAwait(false);
            if (!string.Equals(tier.OriginalName, newName, StringComparison.Ordinal))
            {
                foreach (var customer in _rawCustomers.Where(c => string.Equals(c.TierName, tier.OriginalName, StringComparison.CurrentCultureIgnoreCase)))
                    await _customers.SaveAsync(customer with { TierName = newName }, ct).ConfigureAwait(false);
            }
            await SetFeedbackAsync($"Đã lưu hạng {newName}.", isError: false, ct);
            await ReloadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // History & Loyalty
    public async ValueTask ShowHistoryAsync(CustomerRow row, CancellationToken ct = default)
    {
        _historyCustomerId = row.Id;
        await HistoryCustomerName.UpdateAsync(_ => row.DisplayName, ct);
        await HistoryCustomerPhone.UpdateAsync(_ => row.MaskedPhone, ct);
        await HistoryError.UpdateAsync(_ => string.Empty, ct);
        await IsHistoryOpen.SetAsync(true, ct);
        await LoadHistoryCoreAsync(row.Id, ct);
    }

    private async Task LoadHistoryCoreAsync(string customerId, CancellationToken ct)
    {
        try
        {
            var history = await _historyService.LoadAsync(customerId).ConfigureAwait(false);
            var entries = await _loyaltyLedger.EntriesAsync(customerId, ct).ConfigureAwait(false);

            await HistoryTotalSpendFormatted.UpdateAsync(_ => Money.Format(history.Summary.TotalSpend), ct);
            await HistoryOrderCount.SetAsync(history.Summary.OrderCount, ct);
            await HistoryLastPurchasedText.UpdateAsync(_ => history.Summary.LastPurchasedAt?.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) ?? "Chưa có", ct);

            await HistoryOrders.UpdateAsync(_ => history.Orders.Select(o => new CustomerHistoryOrderRow(
                o.Code,
                o.PlacedAt.ToLocalTime().ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture),
                o.ItemCount,
                Money.Format(o.Total))).ToImmutableList(), ct);

            var orderChoices = history.Orders.Select(o => new CustomerChoiceItem(o.Code, $"{o.Code} · {Money.Format(o.Total)}")).ToImmutableList();
            await HistoryOrderChoices.UpdateAsync(_ => orderChoices, ct);
            if (string.IsNullOrWhiteSpace(await LoyaltyReverseOrderCodeInput) && orderChoices.Count > 0)
                await LoyaltyReverseOrderCodeInput.UpdateAsync(_ => orderChoices[0].Id, ct);

            await HistoryLoyaltyEntries.UpdateAsync(_ => entries
                .OrderByDescending(e => e.CreatedAt)
                .Select(e => new CustomerLoyaltyEntryRow(e.Id, $"{e.Type} · {e.Points:+0;-0;0} điểm · {e.Reason} · {e.CreatedAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)}"))
                .ToImmutableList(), ct);
        }
        catch (Exception ex)
        {
            await HistoryError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask AdjustCustomerPointsAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_historyCustomerId) || _auth.User is null) return;
        await HistoryError.UpdateAsync(_ => string.Empty, ct);
        if (!int.TryParse(await LoyaltyAdjustPointsInput, CultureInfo.InvariantCulture, out var delta) || delta == 0)
        {
            await HistoryError.UpdateAsync(_ => "Nhập số điểm điều chỉnh khác 0.", ct);
            return;
        }
        try
        {
            var reason = await LoyaltyAdjustReasonInput ?? string.Empty;
            await _loyaltyLedger.AdjustAsync(
                _historyCustomerId,
                delta,
                reason,
                _auth.User,
                _auth.WorkSession?.Id ?? "customers",
                $"loyalty-adjust:{_historyCustomerId}:{Guid.NewGuid():N}",
                DateTimeOffset.Now,
                cancellationToken: ct).ConfigureAwait(false);
            await LoyaltyAdjustPointsInput.UpdateAsync(_ => "0", ct);
            await LoyaltyAdjustReasonInput.UpdateAsync(_ => string.Empty, ct);
            await LoadHistoryCoreAsync(_historyCustomerId, ct);
        }
        catch (Exception ex) { await HistoryError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask ReverseCustomerOrderPointsAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_historyCustomerId) || _auth.User is null) return;
        await HistoryError.UpdateAsync(_ => string.Empty, ct);
        var orderCode = await LoyaltyReverseOrderCodeInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(orderCode))
        {
            await HistoryError.UpdateAsync(_ => "Chọn đơn cần đảo điểm.", ct);
            return;
        }
        try
        {
            var reason = await LoyaltyReverseReasonInput ?? string.Empty;
            await _loyaltyLedger.ReverseOrderAsync(
                _historyCustomerId,
                orderCode,
                reason,
                _auth.User,
                _auth.WorkSession?.Id ?? "customers",
                $"loyalty-reverse:{orderCode}",
                DateTimeOffset.Now,
                cancellationToken: ct).ConfigureAwait(false);
            await LoyaltyReverseReasonInput.UpdateAsync(_ => string.Empty, ct);
            await LoadHistoryCoreAsync(_historyCustomerId, ct);
        }
        catch (Exception ex) { await HistoryError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask CloseHistoryAsync(CancellationToken ct = default)
    {
        _historyCustomerId = null;
        await IsHistoryOpen.SetAsync(false, ct);
        await HistoryError.UpdateAsync(_ => string.Empty, ct);
    }

    private static bool TryParseOptionalBirthday(string? text, out DateOnly? birthday)
    {
        birthday = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            return false;
        birthday = parsed;
        return true;
    }

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
