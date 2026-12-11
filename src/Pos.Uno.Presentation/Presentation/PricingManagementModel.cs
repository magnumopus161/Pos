using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record PricingChoiceItem(string Id, string Label);

public sealed partial record PriceBookRow(
    string Id,
    string Name,
    string Code,
    int Version,
    int Priority,
    string ChannelsText,
    string BranchId,
    string TimeWindowText,
    string TimeZoneId,
    string ProductCountText,
    string StatusText,
    bool IsPublished,
    PriceBook Book);

public sealed partial record ServiceChargeRow(
    string Id,
    string Name,
    string Code,
    string ChannelsText,
    string BranchId,
    string ValueText,
    string VatTreatmentText,
    string StatusText,
    bool IsPublished,
    ServiceChargeRule Rule);

public sealed partial record BookPriceLineRow(
    string ProductId,
    string ProductName,
    decimal UnitPrice,
    string UnitPriceFormatted);

public sealed partial record PricingConflictRow(
    string ScopeKey,
    string WinnerRuleId,
    string Resolution);

public sealed partial record PricingAuditRow(
    string Id,
    string Action,
    string SafeSummary,
    string ActorName,
    string TimestampFormatted,
    string Reason);

[ReactiveBindable]
public sealed partial class PricingManagementModel
{
    private readonly IPricingStore _pricing;
    private readonly IProductStore _products;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    private IReadOnlyList<PriceBook> _rawBooks = [];
    private IReadOnlyList<ServiceChargeRule> _rawCharges = [];
    private IReadOnlyList<PricingAuditEvent> _rawAudit = [];
    private IReadOnlyList<Product> _rawProducts = [];
    private readonly List<ProductPrice> _draftPrices = [];

    private string? _bookId;
    private string? _chargeId;
    private string? _bookPreviewFingerprint;
    private string? _chargePreviewFingerprint;

    public PricingManagementModel(IPricingStore pricing, IProductStore products, IPosSession auth, ISettingsStore settings)
    {
        _pricing = pricing ?? throw new ArgumentNullException(nameof(pricing));
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> PricingEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    [Value] public IState<IImmutableList<PriceBookRow>> PriceBooks => State.Value(this, () => (IImmutableList<PriceBookRow>)ImmutableList<PriceBookRow>.Empty);
    [Value] public IState<IImmutableList<ServiceChargeRow>> ServiceCharges => State.Value(this, () => (IImmutableList<ServiceChargeRow>)ImmutableList<ServiceChargeRow>.Empty);
    [Value] public IState<IImmutableList<PricingAuditRow>> AuditEvents => State.Value(this, () => (IImmutableList<PricingAuditRow>)ImmutableList<PricingAuditRow>.Empty);
    [Value] public IState<IImmutableList<PricingChoiceItem>> ProductChoices => State.Value(this, () => (IImmutableList<PricingChoiceItem>)ImmutableList<PricingChoiceItem>.Empty);
    [Value] public IState<IImmutableList<PricingChoiceItem>> TimeZoneChoices => State.Value(this, () => (IImmutableList<PricingChoiceItem>)ImmutableList<PricingChoiceItem>.Empty);

    // PriceBook editor
    public IState<bool> IsBookEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> BookEditorTitle => State<string>.Value(this, () => "Thêm bảng giá");
    public IState<string> BookCodeInput => State<string>.Value(this, () => string.Empty);
    public IState<string> BookNameInput => State<string>.Value(this, () => string.Empty);
    public IState<string> BookBranchInput => State<string>.Value(this, () => "*");
    public IState<string> BookZoneInput => State<string>.Value(this, () => TimeZoneInfo.Local.Id);
    public IState<string> BookFromDateInput => State<string>.Value(this, () => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> BookToDateInput => State<string>.Value(this, () => DateTime.Today.AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> BookStartTimeInput => State<string>.Value(this, () => "00:00");
    public IState<string> BookEndTimeInput => State<string>.Value(this, () => "23:59");
    public IState<string> BookPriorityInput => State<string>.Value(this, () => "0");
    public IState<string> BookVersionInput => State<string>.Value(this, () => "1");
    public IState<bool> BookTakeawayInput => State<bool>.Value(this, () => true);
    public IState<bool> BookDineInInput => State<bool>.Value(this, () => true);
    public IState<bool> BookDeliveryInput => State<bool>.Value(this, () => true);
    public IState<string> BookProductInput => State<string>.Value(this, () => string.Empty);
    public IState<string> BookProductPriceInput => State<string>.Value(this, () => "0");
    public IState<string> BookReasonInput => State<string>.Value(this, () => string.Empty);
    [Value] public IState<IImmutableList<BookPriceLineRow>> BookPrices => State.Value(this, () => (IImmutableList<BookPriceLineRow>)ImmutableList<BookPriceLineRow>.Empty);
    public IState<bool> BookPreviewed => State<bool>.Value(this, () => false);
    [Value] public IState<IImmutableList<PricingConflictRow>> BookConflicts => State.Value(this, () => (IImmutableList<PricingConflictRow>)ImmutableList<PricingConflictRow>.Empty);

    public IState<string> BookFormError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookCodeError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookNameError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookTimeError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookPriorityError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookVersionError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookChannelsError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookProductError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookProductPriceError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookPricesError => State<string>.Value(this, () => string.Empty);
    public IState<string> BookReasonError => State<string>.Value(this, () => string.Empty);

    // ServiceCharge editor
    public IState<bool> IsChargeEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> ChargeEditorTitle => State<string>.Value(this, () => "Thêm phụ thu");
    public IState<string> ChargeCodeInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeNameInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeKindInput => State<string>.Value(this, () => nameof(ServiceChargeKind.Percentage));
    public IState<string> ChargeValueInput => State<string>.Value(this, () => "5");
    public IState<string> ChargeVatInput => State<string>.Value(this, () => nameof(ServiceChargeVatTreatment.Taxable));
    public IState<string> ChargeMinimumInput => State<string>.Value(this, () => "0");
    public IState<string> ChargeBranchInput => State<string>.Value(this, () => "*");
    public IState<string> ChargeZoneInput => State<string>.Value(this, () => TimeZoneInfo.Local.Id);
    public IState<string> ChargeFromDateInput => State<string>.Value(this, () => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ChargeToDateInput => State<string>.Value(this, () => DateTime.Today.AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ChargeStartTimeInput => State<string>.Value(this, () => "00:00");
    public IState<string> ChargeEndTimeInput => State<string>.Value(this, () => "23:59");
    public IState<string> ChargePriorityInput => State<string>.Value(this, () => "0");
    public IState<string> ChargeGroupInput => State<string>.Value(this, () => "service");
    public IState<string> ChargeVersionInput => State<string>.Value(this, () => "1");
    public IState<bool> ChargeCombinableInput => State<bool>.Value(this, () => false);
    public IState<bool> ChargeTakeawayInput => State<bool>.Value(this, () => true);
    public IState<bool> ChargeDineInInput => State<bool>.Value(this, () => true);
    public IState<bool> ChargeDeliveryInput => State<bool>.Value(this, () => true);
    public IState<string> ChargeReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> ChargePreviewed => State<bool>.Value(this, () => false);
    [Value] public IState<IImmutableList<PricingConflictRow>> ChargeConflicts => State.Value(this, () => (IImmutableList<PricingConflictRow>)ImmutableList<PricingConflictRow>.Empty);

    public IState<string> ChargeFormError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeReasonError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeCodeError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeNameError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeValueError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeMinimumError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeTimeError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargePriorityError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeGroupError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeVersionError => State<string>.Value(this, () => string.Empty);
    public IState<string> ChargeChannelsError => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        await TimeZoneChoices.UpdateAsync(_ => BuildTimeZoneChoices().ToImmutableList(), ct);
        await LoadAsync(ct);
    }

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
            await PricingEnabled.SetAsync(toggles.PricingEnabled, ct);

            _rawProducts = [.. (await _products.AllAsync().ConfigureAwait(false)).Where(p => !p.IsArchived)];
            var productChoices = _rawProducts.Select(p => new PricingChoiceItem(p.Id, $"{p.Name} · {Money.Format(p.Price)}")).ToImmutableList();
            await ProductChoices.UpdateAsync(_ => productChoices, ct);
            if (string.IsNullOrEmpty(await BookProductInput) && productChoices.Count > 0)
                await BookProductInput.UpdateAsync(_ => productChoices[0].Id, ct);

            _rawBooks = await _pricing.PriceBooksAsync(ct).ConfigureAwait(false);
            _rawCharges = await _pricing.ServiceChargesAsync(ct).ConfigureAwait(false);
            _rawAudit = await _pricing.AuditAsync(cancellationToken: ct).ConfigureAwait(false);

            await PriceBooks.UpdateAsync(_ => _rawBooks.Select(b => new PriceBookRow(
                b.Id,
                b.Name,
                b.Code,
                b.Version,
                b.Priority,
                FormatChannels(b.Channels),
                b.BranchId,
                $"{b.StartsAt:HH:mm}–{b.EndsAt:HH:mm}",
                b.TimeZoneId,
                $"{b.Prices.Count} món",
                StatusText(b.Status),
                b.Status == PricingRuleStatus.Published,
                b)).ToImmutableList(), ct);

            await ServiceCharges.UpdateAsync(_ => _rawCharges.Select(c => new ServiceChargeRow(
                c.Id,
                c.Name,
                c.Code,
                FormatChannels(c.Channels),
                c.BranchId,
                c.Kind == ServiceChargeKind.Percentage ? $"{c.Value:0.##}%" : Money.Format(c.Value),
                c.VatTreatment == ServiceChargeVatTreatment.Taxable ? "Taxable" : "Non-taxable",
                StatusText(c.Status),
                c.Status == PricingRuleStatus.Published,
                c)).ToImmutableList(), ct);

            await AuditEvents.UpdateAsync(_ => _rawAudit.Take(20).Select(a => new PricingAuditRow(
                a.Id,
                a.Action,
                a.SafeSummary,
                a.ActorName,
                a.Timestamp.LocalDateTime.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture),
                a.Reason)).ToImmutableList(), ct);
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

    // PriceBook Editor
    public async ValueTask NewBookAsync(CancellationToken ct = default)
    {
        await ClearBookErrorsAsync(ct);
        _bookId = Guid.NewGuid().ToString("N");
        _bookPreviewFingerprint = null;
        _draftPrices.Clear();

        await BookEditorTitle.UpdateAsync(_ => "Thêm bảng giá", ct);
        await BookCodeInput.UpdateAsync(_ => string.Empty, ct);
        await BookNameInput.UpdateAsync(_ => string.Empty, ct);
        await BookBranchInput.UpdateAsync(_ => "*", ct);
        await BookZoneInput.UpdateAsync(_ => TimeZoneInfo.Local.Id, ct);
        await BookFromDateInput.UpdateAsync(_ => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await BookToDateInput.UpdateAsync(_ => DateTime.Today.AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await BookStartTimeInput.UpdateAsync(_ => "00:00", ct);
        await BookEndTimeInput.UpdateAsync(_ => "23:59", ct);
        await BookPriorityInput.UpdateAsync(_ => "0", ct);
        await BookVersionInput.UpdateAsync(_ => "1", ct);
        await BookTakeawayInput.SetAsync(true, ct);
        await BookDineInInput.SetAsync(true, ct);
        await BookDeliveryInput.SetAsync(true, ct);
        await BookProductInput.UpdateAsync(_ => _rawProducts.FirstOrDefault()?.Id ?? string.Empty, ct);
        await BookProductPriceInput.UpdateAsync(_ => "0", ct);
        await BookReasonInput.UpdateAsync(_ => string.Empty, ct);
        await BookPreviewed.SetAsync(false, ct);
        await BookConflicts.UpdateAsync(_ => ImmutableList<PricingConflictRow>.Empty, ct);
        await RefreshDraftBookPricesAsync(ct);
        await IsBookEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask EditBookAsync(PriceBookRow row, CancellationToken ct = default)
    {
        var b = row.Book;
        await ClearBookErrorsAsync(ct);
        _bookId = b.Id;
        _bookPreviewFingerprint = null;
        _draftPrices.Clear();
        _draftPrices.AddRange(b.Prices);

        await BookEditorTitle.UpdateAsync(_ => $"Sửa bảng giá · {b.Name}", ct);
        await BookCodeInput.UpdateAsync(_ => b.Code, ct);
        await BookNameInput.UpdateAsync(_ => b.Name, ct);
        await BookBranchInput.UpdateAsync(_ => b.BranchId, ct);
        await BookZoneInput.UpdateAsync(_ => b.TimeZoneId, ct);
        await BookFromDateInput.UpdateAsync(_ => b.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await BookToDateInput.UpdateAsync(_ => b.EffectiveTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await BookStartTimeInput.UpdateAsync(_ => b.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await BookEndTimeInput.UpdateAsync(_ => b.EndsAt.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await BookPriorityInput.UpdateAsync(_ => b.Priority.ToString(CultureInfo.InvariantCulture), ct);
        await BookVersionInput.UpdateAsync(_ => b.Version.ToString(CultureInfo.InvariantCulture), ct);
        await BookTakeawayInput.SetAsync(b.Channels.Contains(SalesChannel.Takeaway), ct);
        await BookDineInInput.SetAsync(b.Channels.Contains(SalesChannel.DineIn), ct);
        await BookDeliveryInput.SetAsync(b.Channels.Contains(SalesChannel.Delivery), ct);
        await BookReasonInput.UpdateAsync(_ => string.Empty, ct);
        await BookPreviewed.SetAsync(false, ct);
        await BookConflicts.UpdateAsync(_ => ImmutableList<PricingConflictRow>.Empty, ct);
        await RefreshDraftBookPricesAsync(ct);
        await IsBookEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseBookEditorAsync(CancellationToken ct = default)
        => await IsBookEditorOpen.SetAsync(false, ct);

    public async ValueTask AddBookPriceAsync(CancellationToken ct = default)
    {
        await BookProductError.UpdateAsync(_ => string.Empty, ct);
        await BookProductPriceError.UpdateAsync(_ => string.Empty, ct);
        await BookFormError.UpdateAsync(_ => string.Empty, ct);

        var productId = await BookProductInput ?? string.Empty;
        var priceText = await BookProductPriceInput ?? string.Empty;
        var hasError = false;
        if (string.IsNullOrWhiteSpace(productId))
        {
            await BookProductError.UpdateAsync(_ => "Chọn món.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(priceText, CultureInfo.InvariantCulture, out var unitPrice) && !decimal.TryParse(priceText, out unitPrice))
            || unitPrice < 0m || decimal.Truncate(unitPrice) != unitPrice)
        {
            await BookProductPriceError.UpdateAsync(_ => "Giá VND phải là số nguyên không âm.", ct);
            hasError = true;
        }
        if (hasError) return;

        _draftPrices.RemoveAll(p => p.ProductId == productId);
        _draftPrices.Add(new ProductPrice(productId, unitPrice));
        _bookPreviewFingerprint = null;
        await BookPricesError.UpdateAsync(_ => string.Empty, ct);
        await RefreshDraftBookPricesAsync(ct);
    }

    public async ValueTask RemoveBookPriceAsync(BookPriceLineRow row, CancellationToken ct = default)
    {
        _draftPrices.RemoveAll(p => p.ProductId == row.ProductId);
        _bookPreviewFingerprint = null;
        await RefreshDraftBookPricesAsync(ct);
    }

    public async ValueTask PreviewBookAsync(CancellationToken ct = default)
    {
        var candidate = await TryBuildBookAsync(PricingRuleStatus.Published, ct);
        if (candidate is null) return;
        try
        {
            var conflicts = PricingRules.PreviewConflicts([.. _rawBooks.Where(x => x.Id != candidate.Id), candidate], _rawCharges);
            await BookConflicts.UpdateAsync(_ => conflicts.Select(c => new PricingConflictRow(c.ScopeKey, c.WinnerRuleId, c.Resolution)).ToImmutableList(), ct);
            _bookPreviewFingerprint = Fingerprint(candidate);
            await BookPreviewed.SetAsync(true, ct);
            await BookFormError.UpdateAsync(_ => string.Empty, ct);
        }
        catch (Exception ex) { await BookFormError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask SaveBookDraftAsync(CancellationToken ct = default) => await SaveBookAsync(PricingRuleStatus.Draft, requirePreview: false, ct);
    public async ValueTask PublishBookAsync(CancellationToken ct = default) => await SaveBookAsync(PricingRuleStatus.Published, requirePreview: true, ct);

    private async Task SaveBookAsync(PricingRuleStatus status, bool requirePreview, CancellationToken ct)
    {
        if (_auth.User is null)
        {
            await BookFormError.UpdateAsync(_ => "Cần đăng nhập để lưu bảng giá.", ct);
            return;
        }

        var reason = (await BookReasonInput ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            await BookReasonError.UpdateAsync(_ => "Nhập lý do thay đổi để lưu vào audit.", ct);
            return;
        }
        await BookReasonError.UpdateAsync(_ => string.Empty, ct);

        var candidate = await TryBuildBookAsync(status, ct);
        if (candidate is null) return;

        try
        {
            if (requirePreview && _bookPreviewFingerprint != Fingerprint(candidate))
                throw new InvalidOperationException("Dữ liệu đã thay đổi hoặc chưa preview. Hãy xem xung đột lại trước khi phát hành.");

            await _pricing.SavePriceBookAsync(candidate, _auth.User, reason, ct).ConfigureAwait(false);
            await IsBookEditorOpen.SetAsync(false, ct);
            await SetFeedbackAsync($"Đã lưu bảng giá {candidate.Name}.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await BookFormError.UpdateAsync(_ => ex.Message, ct); }
    }

    private async Task<PriceBook?> TryBuildBookAsync(PricingRuleStatus status, CancellationToken ct)
    {
        await ClearBookErrorsAsync(ct);

        var code = await BookCodeInput ?? string.Empty;
        var name = await BookNameInput ?? string.Empty;
        var branch = await BookBranchInput ?? "*";
        var zone = await BookZoneInput ?? TimeZoneInfo.Local.Id;
        var fromDateText = await BookFromDateInput ?? string.Empty;
        var toDateText = await BookToDateInput ?? string.Empty;
        var startText = await BookStartTimeInput ?? string.Empty;
        var endText = await BookEndTimeInput ?? string.Empty;
        var priorityText = await BookPriorityInput ?? string.Empty;
        var versionText = await BookVersionInput ?? string.Empty;
        var channels = BuildChannels(await BookTakeawayInput, await BookDineInInput, await BookDeliveryInput);

        var hasError = false;
        if (string.IsNullOrWhiteSpace(code)) { await BookCodeError.UpdateAsync(_ => "Mã rule là bắt buộc.", ct); hasError = true; }
        if (string.IsNullOrWhiteSpace(name)) { await BookNameError.UpdateAsync(_ => "Tên rule là bắt buộc.", ct); hasError = true; }
        if (channels.Count == 0) { await BookChannelsError.UpdateAsync(_ => "Phải chọn ít nhất một kênh bán.", ct); hasError = true; }
        if (_draftPrices.Count == 0) { await BookPricesError.UpdateAsync(_ => "Bảng giá phải có ít nhất một món.", ct); hasError = true; }
        if (!int.TryParse(priorityText, CultureInfo.InvariantCulture, out var priority)) { await BookPriorityError.UpdateAsync(_ => "Ưu tiên phải là số nguyên.", ct); hasError = true; }
        if (!int.TryParse(versionText, CultureInfo.InvariantCulture, out var version) || version < 1) { await BookVersionError.UpdateAsync(_ => "Phiên bản rule không hợp lệ.", ct); hasError = true; }

        DateOnly fromDate = default, toDate = default;
        if (!DateOnly.TryParse(fromDateText, CultureInfo.InvariantCulture, out fromDate)
            || !DateOnly.TryParse(toDateText, CultureInfo.InvariantCulture, out toDate)
            || fromDate > toDate)
        {
            await BookDateError.UpdateAsync(_ => "Hiệu lực từ phải nhỏ hơn hoặc bằng hiệu lực đến.", ct);
            hasError = true;
        }
        TimeOnly startTime = default, endTime = default;
        if (!TimeOnly.TryParse(startText, CultureInfo.InvariantCulture, out startTime)
            || !TimeOnly.TryParse(endText, CultureInfo.InvariantCulture, out endTime))
        {
            await BookTimeError.UpdateAsync(_ => "Giờ bắt đầu và giờ kết thúc phải đúng định dạng HH:mm.", ct);
            hasError = true;
        }
        else if (fromDate == toDate && startTime >= endTime)
        {
            await BookTimeError.UpdateAsync(_ => "Giờ bắt đầu phải nhỏ hơn giờ kết thúc khi hiệu lực trong cùng một ngày.", ct);
            hasError = true;
        }
        if (hasError) return null;

        try
        {
            return PricingRules.Validate(new PriceBook(
                _bookId ?? Guid.NewGuid().ToString("N"),
                code,
                name,
                channels,
                [.. _draftPrices],
                At(fromDate, end: false, zone),
                At(toDate, end: true, zone),
                zone,
                Enum.GetValues<DayOfWeek>(),
                startTime,
                endTime,
                priority,
                branch,
                status,
                version));
        }
        catch (Exception ex)
        {
            await BookFormError.UpdateAsync(_ => ex.Message, ct);
            return null;
        }
    }

    // ServiceCharge Editor
    public async ValueTask NewChargeAsync(CancellationToken ct = default)
    {
        await ClearChargeErrorsAsync(ct);
        _chargeId = Guid.NewGuid().ToString("N");
        _chargePreviewFingerprint = null;

        await ChargeEditorTitle.UpdateAsync(_ => "Thêm phụ thu", ct);
        await ChargeCodeInput.UpdateAsync(_ => string.Empty, ct);
        await ChargeNameInput.UpdateAsync(_ => string.Empty, ct);
        await ChargeKindInput.UpdateAsync(_ => nameof(ServiceChargeKind.Percentage), ct);
        await ChargeValueInput.UpdateAsync(_ => "5", ct);
        await ChargeVatInput.UpdateAsync(_ => nameof(ServiceChargeVatTreatment.Taxable), ct);
        await ChargeMinimumInput.UpdateAsync(_ => "0", ct);
        await ChargeBranchInput.UpdateAsync(_ => "*", ct);
        await ChargeZoneInput.UpdateAsync(_ => TimeZoneInfo.Local.Id, ct);
        await ChargeFromDateInput.UpdateAsync(_ => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await ChargeToDateInput.UpdateAsync(_ => DateTime.Today.AddYears(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await ChargeStartTimeInput.UpdateAsync(_ => "00:00", ct);
        await ChargeEndTimeInput.UpdateAsync(_ => "23:59", ct);
        await ChargePriorityInput.UpdateAsync(_ => "0", ct);
        await ChargeGroupInput.UpdateAsync(_ => "service", ct);
        await ChargeVersionInput.UpdateAsync(_ => "1", ct);
        await ChargeCombinableInput.SetAsync(false, ct);
        await ChargeTakeawayInput.SetAsync(true, ct);
        await ChargeDineInInput.SetAsync(true, ct);
        await ChargeDeliveryInput.SetAsync(true, ct);
        await ChargeReasonInput.UpdateAsync(_ => string.Empty, ct);
        await ChargePreviewed.SetAsync(false, ct);
        await ChargeConflicts.UpdateAsync(_ => ImmutableList<PricingConflictRow>.Empty, ct);
        await IsChargeEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask EditChargeAsync(ServiceChargeRow row, CancellationToken ct = default)
    {
        var c = row.Rule;
        await ClearChargeErrorsAsync(ct);
        _chargeId = c.Id;
        _chargePreviewFingerprint = null;

        await ChargeEditorTitle.UpdateAsync(_ => $"Sửa phụ thu · {c.Name}", ct);
        await ChargeCodeInput.UpdateAsync(_ => c.Code, ct);
        await ChargeNameInput.UpdateAsync(_ => c.Name, ct);
        await ChargeKindInput.UpdateAsync(_ => c.Kind.ToString(), ct);
        await ChargeValueInput.UpdateAsync(_ => c.Value.ToString("0.##", CultureInfo.InvariantCulture), ct);
        await ChargeVatInput.UpdateAsync(_ => c.VatTreatment.ToString(), ct);
        await ChargeMinimumInput.UpdateAsync(_ => c.MinimumSpend.ToString("0", CultureInfo.InvariantCulture), ct);
        await ChargeBranchInput.UpdateAsync(_ => c.BranchId, ct);
        await ChargeZoneInput.UpdateAsync(_ => c.TimeZoneId, ct);
        await ChargeFromDateInput.UpdateAsync(_ => c.EffectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await ChargeToDateInput.UpdateAsync(_ => c.EffectiveTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await ChargeStartTimeInput.UpdateAsync(_ => c.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await ChargeEndTimeInput.UpdateAsync(_ => c.EndsAt.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await ChargePriorityInput.UpdateAsync(_ => c.Priority.ToString(CultureInfo.InvariantCulture), ct);
        await ChargeGroupInput.UpdateAsync(_ => c.StackingGroup, ct);
        await ChargeVersionInput.UpdateAsync(_ => c.Version.ToString(CultureInfo.InvariantCulture), ct);
        await ChargeCombinableInput.SetAsync(c.Combinable, ct);
        await ChargeTakeawayInput.SetAsync(c.Channels.Contains(SalesChannel.Takeaway), ct);
        await ChargeDineInInput.SetAsync(c.Channels.Contains(SalesChannel.DineIn), ct);
        await ChargeDeliveryInput.SetAsync(c.Channels.Contains(SalesChannel.Delivery), ct);
        await ChargeReasonInput.UpdateAsync(_ => string.Empty, ct);
        await ChargePreviewed.SetAsync(false, ct);
        await ChargeConflicts.UpdateAsync(_ => ImmutableList<PricingConflictRow>.Empty, ct);
        await IsChargeEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseChargeEditorAsync(CancellationToken ct = default)
        => await IsChargeEditorOpen.SetAsync(false, ct);

    public async ValueTask PreviewChargeAsync(CancellationToken ct = default)
    {
        var candidate = await TryBuildChargeAsync(PricingRuleStatus.Published, ct);
        if (candidate is null) return;
        try
        {
            var conflicts = PricingRules.PreviewConflicts(_rawBooks, [.. _rawCharges.Where(x => x.Id != candidate.Id), candidate]);
            await ChargeConflicts.UpdateAsync(_ => conflicts.Select(c => new PricingConflictRow(c.ScopeKey, c.WinnerRuleId, c.Resolution)).ToImmutableList(), ct);
            _chargePreviewFingerprint = Fingerprint(candidate);
            await ChargePreviewed.SetAsync(true, ct);
            await ChargeFormError.UpdateAsync(_ => string.Empty, ct);
        }
        catch (Exception ex) { await ChargeFormError.UpdateAsync(_ => ex.Message, ct); }
    }

    public async ValueTask SaveChargeDraftAsync(CancellationToken ct = default) => await SaveChargeAsync(PricingRuleStatus.Draft, requirePreview: false, ct);
    public async ValueTask PublishChargeAsync(CancellationToken ct = default) => await SaveChargeAsync(PricingRuleStatus.Published, requirePreview: true, ct);

    private async Task SaveChargeAsync(PricingRuleStatus status, bool requirePreview, CancellationToken ct)
    {
        if (_auth.User is null)
        {
            await ChargeFormError.UpdateAsync(_ => "Cần đăng nhập để lưu phụ thu.", ct);
            return;
        }

        var reason = (await ChargeReasonInput ?? string.Empty).Trim();
        if (reason.Length == 0)
        {
            await ChargeReasonError.UpdateAsync(_ => "Nhập lý do thay đổi để lưu vào audit.", ct);
            return;
        }
        await ChargeReasonError.UpdateAsync(_ => string.Empty, ct);

        var candidate = await TryBuildChargeAsync(status, ct);
        if (candidate is null) return;

        try
        {
            if (requirePreview && _chargePreviewFingerprint != Fingerprint(candidate))
                throw new InvalidOperationException("Dữ liệu đã thay đổi hoặc chưa preview. Hãy xem xung đột lại trước khi phát hành.");

            await _pricing.SaveServiceChargeAsync(candidate, _auth.User, reason, ct).ConfigureAwait(false);
            await IsChargeEditorOpen.SetAsync(false, ct);
            await SetFeedbackAsync($"Đã lưu phụ thu {candidate.Name}.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await ChargeFormError.UpdateAsync(_ => ex.Message, ct); }
    }

    private async Task<ServiceChargeRule?> TryBuildChargeAsync(PricingRuleStatus status, CancellationToken ct)
    {
        await ClearChargeErrorsAsync(ct);

        var code = await ChargeCodeInput ?? string.Empty;
        var name = await ChargeNameInput ?? string.Empty;
        var kindText = await ChargeKindInput ?? nameof(ServiceChargeKind.Percentage);
        var valueText = await ChargeValueInput ?? string.Empty;
        var vatText = await ChargeVatInput ?? nameof(ServiceChargeVatTreatment.Taxable);
        var minText = await ChargeMinimumInput ?? "0";
        var branch = await ChargeBranchInput ?? "*";
        var zone = await ChargeZoneInput ?? TimeZoneInfo.Local.Id;
        var fromDateText = await ChargeFromDateInput ?? string.Empty;
        var toDateText = await ChargeToDateInput ?? string.Empty;
        var startText = await ChargeStartTimeInput ?? string.Empty;
        var endText = await ChargeEndTimeInput ?? string.Empty;
        var priorityText = await ChargePriorityInput ?? "0";
        var group = await ChargeGroupInput ?? "service";
        var versionText = await ChargeVersionInput ?? "1";
        var combinable = await ChargeCombinableInput;
        var channels = BuildChannels(await ChargeTakeawayInput, await ChargeDineInInput, await ChargeDeliveryInput);

        var hasError = false;
        if (string.IsNullOrWhiteSpace(code)) { await ChargeCodeError.UpdateAsync(_ => "Mã rule là bắt buộc.", ct); hasError = true; }
        if (string.IsNullOrWhiteSpace(name)) { await ChargeNameError.UpdateAsync(_ => "Tên rule là bắt buộc.", ct); hasError = true; }
        if (channels.Count == 0) { await ChargeChannelsError.UpdateAsync(_ => "Phải chọn ít nhất một kênh bán.", ct); hasError = true; }

        Enum.TryParse<ServiceChargeKind>(kindText, out var kind);
        Enum.TryParse<ServiceChargeVatTreatment>(vatText, out var vat);

        if (!decimal.TryParse(valueText, CultureInfo.InvariantCulture, out var value) && !decimal.TryParse(valueText, out value))
        {
            await ChargeValueError.UpdateAsync(_ => "Giá trị phải là số.", ct);
            hasError = true;
        }
        else if (kind == ServiceChargeKind.Percentage && (value <= 0m || value > 100m))
        {
            await ChargeValueError.UpdateAsync(_ => "Tỷ lệ phụ thu phải lớn hơn 0 và không quá 100%.", ct);
            hasError = true;
        }
        else if (kind == ServiceChargeKind.FixedAmount && (value <= 0m || decimal.Truncate(value) != value))
        {
            await ChargeValueError.UpdateAsync(_ => "Phụ thu cố định phải là VND nguyên dương.", ct);
            hasError = true;
        }

        if ((!decimal.TryParse(minText, CultureInfo.InvariantCulture, out var minSpend) && !decimal.TryParse(minText, out minSpend)) || minSpend < 0m)
        {
            await ChargeMinimumError.UpdateAsync(_ => "Đơn tối thiểu phải là số không âm.", ct);
            hasError = true;
        }
        if (!int.TryParse(priorityText, CultureInfo.InvariantCulture, out var priority)) { await ChargePriorityError.UpdateAsync(_ => "Ưu tiên phải là số nguyên.", ct); hasError = true; }
        if (string.IsNullOrWhiteSpace(group)) { await ChargeGroupError.UpdateAsync(_ => "Nhóm xung đột là bắt buộc.", ct); hasError = true; }
        if (!int.TryParse(versionText, CultureInfo.InvariantCulture, out var version) || version < 1) { await ChargeVersionError.UpdateAsync(_ => "Phiên bản rule không hợp lệ.", ct); hasError = true; }

        DateOnly fromDate = default, toDate = default;
        if (!DateOnly.TryParse(fromDateText, CultureInfo.InvariantCulture, out fromDate)
            || !DateOnly.TryParse(toDateText, CultureInfo.InvariantCulture, out toDate)
            || fromDate > toDate)
        {
            await ChargeDateError.UpdateAsync(_ => "Hiệu lực từ phải nhỏ hơn hoặc bằng hiệu lực đến.", ct);
            hasError = true;
        }
        TimeOnly startTime = default, endTime = default;
        if (!TimeOnly.TryParse(startText, CultureInfo.InvariantCulture, out startTime)
            || !TimeOnly.TryParse(endText, CultureInfo.InvariantCulture, out endTime))
        {
            await ChargeTimeError.UpdateAsync(_ => "Giờ bắt đầu và giờ kết thúc phải đúng định dạng HH:mm.", ct);
            hasError = true;
        }
        else if (fromDate == toDate && startTime >= endTime)
        {
            await ChargeTimeError.UpdateAsync(_ => "Giờ bắt đầu phải nhỏ hơn giờ kết thúc khi hiệu lực trong cùng một ngày.", ct);
            hasError = true;
        }
        if (hasError) return null;

        try
        {
            return PricingRules.Validate(new ServiceChargeRule(
                _chargeId ?? Guid.NewGuid().ToString("N"),
                code,
                name,
                channels,
                kind,
                value,
                vat,
                At(fromDate, end: false, zone),
                At(toDate, end: true, zone),
                zone,
                Enum.GetValues<DayOfWeek>(),
                startTime,
                endTime,
                minSpend,
                priority,
                branch,
                group,
                combinable,
                status,
                version));
        }
        catch (Exception ex)
        {
            await ChargeFormError.UpdateAsync(_ => ex.Message, ct);
            return null;
        }
    }

    private async Task RefreshDraftBookPricesAsync(CancellationToken ct)
    {
        var rows = _draftPrices.Select(p =>
        {
            var name = _rawProducts.FirstOrDefault(x => x.Id == p.ProductId)?.Name ?? p.ProductId;
            return new BookPriceLineRow(p.ProductId, name, p.UnitPrice, Money.Format(p.UnitPrice));
        }).ToImmutableList();
        await BookPrices.UpdateAsync(_ => rows, ct);
    }

    private static DateTimeOffset At(DateOnly date, bool end, string zoneId)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(end ? new TimeOnly(23, 59, 59) : TimeOnly.MinValue), DateTimeKind.Unspecified);
        var zone = PricingRules.ResolveTimeZone(zoneId);
        if (zone.IsInvalidTime(local))
            throw new InvalidOperationException("Thời điểm hiệu lực rơi vào giờ DST không tồn tại.");
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    private static IReadOnlyList<SalesChannel> BuildChannels(bool takeaway, bool dineIn, bool delivery)
    {
        var result = new List<SalesChannel>();
        if (takeaway) result.Add(SalesChannel.Takeaway);
        if (dineIn) result.Add(SalesChannel.DineIn);
        if (delivery) result.Add(SalesChannel.Delivery);
        return result;
    }

    private static IReadOnlyList<PricingChoiceItem> BuildTimeZoneChoices()
    {
        var local = TimeZoneInfo.Local.Id;
        return TimeZoneInfo.GetSystemTimeZones()
            .OrderByDescending(z => z.Id == local)
            .ThenBy(z => z.BaseUtcOffset)
            .ThenBy(z => z.Id)
            .Select(z =>
            {
                var offset = $"UTC{(z.BaseUtcOffset < TimeSpan.Zero ? "-" : "+")}{z.BaseUtcOffset.Duration():hh\\:mm}";
                var compact = z.Id.Replace(" Standard Time", string.Empty).Replace(" Daylight Time", string.Empty);
                if (compact.Length > 18) compact = compact[..18] + "…";
                var label = z.Id == local ? $"Máy · {offset}" : $"{offset} · {compact}";
                return new PricingChoiceItem(z.Id, label);
            })
            .ToArray();
    }

    private static string FormatChannels(IReadOnlyList<SalesChannel> channels) =>
        string.Join(", ", channels.Select(c => c switch
        {
            SalesChannel.Takeaway => "Mang đi",
            SalesChannel.DineIn => "Tại chỗ",
            _ => "Giao hàng"
        }));

    private static string StatusText(PricingRuleStatus status) => status switch
    {
        PricingRuleStatus.Draft => "Nháp",
        PricingRuleStatus.Published => "Đã phát hành",
        _ => "Lưu trữ"
    };

    private static string Fingerprint<T>(T value) => JsonSerializer.Serialize(value);

    private async Task ClearBookErrorsAsync(CancellationToken ct)
    {
        await BookFormError.UpdateAsync(_ => string.Empty, ct);
        await BookCodeError.UpdateAsync(_ => string.Empty, ct);
        await BookNameError.UpdateAsync(_ => string.Empty, ct);
        await BookDateError.UpdateAsync(_ => string.Empty, ct);
        await BookTimeError.UpdateAsync(_ => string.Empty, ct);
        await BookPriorityError.UpdateAsync(_ => string.Empty, ct);
        await BookVersionError.UpdateAsync(_ => string.Empty, ct);
        await BookChannelsError.UpdateAsync(_ => string.Empty, ct);
        await BookProductError.UpdateAsync(_ => string.Empty, ct);
        await BookProductPriceError.UpdateAsync(_ => string.Empty, ct);
        await BookPricesError.UpdateAsync(_ => string.Empty, ct);
    }

    private async Task ClearChargeErrorsAsync(CancellationToken ct)
    {
        await ChargeFormError.UpdateAsync(_ => string.Empty, ct);
        await ChargeCodeError.UpdateAsync(_ => string.Empty, ct);
        await ChargeNameError.UpdateAsync(_ => string.Empty, ct);
        await ChargeValueError.UpdateAsync(_ => string.Empty, ct);
        await ChargeMinimumError.UpdateAsync(_ => string.Empty, ct);
        await ChargeDateError.UpdateAsync(_ => string.Empty, ct);
        await ChargeTimeError.UpdateAsync(_ => string.Empty, ct);
        await ChargePriorityError.UpdateAsync(_ => string.Empty, ct);
        await ChargeGroupError.UpdateAsync(_ => string.Empty, ct);
        await ChargeVersionError.UpdateAsync(_ => string.Empty, ct);
        await ChargeChannelsError.UpdateAsync(_ => string.Empty, ct);
    }

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
