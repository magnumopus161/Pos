using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record PromotionChoiceItem(string Id, string Label);

public sealed partial record PromotionRuleRow(
    string Id,
    string Label,
    string BenefitText,
    string StackingGroup,
    bool Combinable,
    int Priority,
    int Version,
    string DateRangeText,
    string MinimumSpendText,
    bool IsActive,
    string StatusText,
    string ToggleText,
    PromotionRule Rule);

public sealed partial record CouponRow(
    string Id,
    string Code,
    string Label,
    string BenefitText,
    string UsageText,
    string DateRangeText,
    bool Combinable,
    bool IsActive,
    string StatusText,
    string ToggleText,
    Coupon Coupon);

[ReactiveBindable]
public sealed partial class PromotionManagementModel
{
    public const string CustomStackingGroupValue = "__custom__";

    private readonly IPromotionStore _promotions;
    private readonly ICouponStore _coupons;
    private readonly ISettingsStore _settings;

    private IReadOnlyList<PromotionRule> _rawRules = [];
    private IReadOnlyList<Coupon> _rawCoupons = [];
    private string? _editingPromoId;
    private string? _editingCouponId;

    public PromotionManagementModel(IPromotionStore promotions, ICouponStore coupons, ISettingsStore settings)
    {
        _promotions = promotions ?? throw new ArgumentNullException(nameof(promotions));
        _coupons = coupons ?? throw new ArgumentNullException(nameof(coupons));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> PromotionsEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    [Value] public IState<IImmutableList<PromotionRuleRow>> Promotions => State.Value(this, () => (IImmutableList<PromotionRuleRow>)ImmutableList<PromotionRuleRow>.Empty);
    [Value] public IState<IImmutableList<CouponRow>> Coupons => State.Value(this, () => (IImmutableList<CouponRow>)ImmutableList<CouponRow>.Empty);
    [Value] public IState<IImmutableList<PromotionChoiceItem>> StackingGroupChoices => State.Value(this, () => (IImmutableList<PromotionChoiceItem>)ImmutableList<PromotionChoiceItem>.Empty);

    // Promotion editor
    public IState<bool> IsPromotionEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> PromotionEditorTitle => State<string>.Value(this, () => "Thêm khuyến mãi");
    public IState<string> PromoLabelInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoKindInput => State<string>.Value(this, () => nameof(PriceAdjustmentKind.Percentage));
    public IState<string> PromoValueInput => State<string>.Value(this, () => "10");
    public IState<string> PromoMinimumSpendInput => State<string>.Value(this, () => "0");
    public IState<string> PromoPriorityInput => State<string>.Value(this, () => "0");
    public IState<string> PromoStartsDateInput => State<string>.Value(this, () => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> PromoStartsTimeInput => State<string>.Value(this, () => "00:00");
    public IState<string> PromoEndsDateInput => State<string>.Value(this, () => DateTime.Today.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> PromoEndsTimeInput => State<string>.Value(this, () => "23:59");
    public IState<string> PromoStackingGroupChoiceInput => State<string>.Value(this, () => "default");
    public IState<string> PromoCustomStackingGroupInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> IsCustomStackingGroup => State<bool>.Value(this, () => false);
    public IState<string> PromoVersionInput => State<string>.Value(this, () => "1");
    public IState<bool> PromoIsActiveInput => State<bool>.Value(this, () => true);
    public IState<bool> PromoCombinableInput => State<bool>.Value(this, () => false);

    public IState<string> PromoFormError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoLabelError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoValueError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoMinimumError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoPriorityError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoVersionError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> PromoGroupError => State<string>.Value(this, () => string.Empty);

    // Coupon editor
    public IState<bool> IsCouponEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> CouponEditorTitle => State<string>.Value(this, () => "Thêm coupon");
    public IState<string> CouponCodeInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponLabelInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponKindInput => State<string>.Value(this, () => nameof(PriceAdjustmentKind.FixedAmount));
    public IState<string> CouponValueInput => State<string>.Value(this, () => "10000");
    public IState<string> CouponMinimumInput => State<string>.Value(this, () => "0");
    public IState<string> CouponLimitInput => State<string>.Value(this, () => "0");
    public IState<string> CouponStartsDateInput => State<string>.Value(this, () => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> CouponStartsTimeInput => State<string>.Value(this, () => "00:00");
    public IState<string> CouponEndsDateInput => State<string>.Value(this, () => DateTime.Today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> CouponEndsTimeInput => State<string>.Value(this, () => "23:59");
    public IState<bool> CouponCombinableInput => State<bool>.Value(this, () => false);

    public IState<string> CouponFormError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponCodeError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponLabelError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponKindError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponValueError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponMinimumError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponLimitError => State<string>.Value(this, () => string.Empty);
    public IState<string> CouponDateError => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default) => await LoadAsync(ct);

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
            await PromotionsEnabled.SetAsync(toggles.PromotionsEnabled, ct);

            _rawRules = await _promotions.AllAsync(ct).ConfigureAwait(false);
            _rawCoupons = await _coupons.AllAsync(ct).ConfigureAwait(false);

            await Promotions.UpdateAsync(_ => _rawRules.Select(r => new PromotionRuleRow(
                r.Id,
                r.Label,
                r.Kind == PriceAdjustmentKind.Percentage ? $"Giảm {r.Value:0.##}%" : $"Giảm {Money.Format(r.Value)}",
                string.IsNullOrWhiteSpace(r.StackingGroup) ? "default" : r.StackingGroup,
                r.Combinable,
                r.Priority,
                r.Version,
                $"{r.StartsAt.LocalDateTime:dd/MM HH:mm} – {r.EndsAt.LocalDateTime:dd/MM HH:mm}",
                r.MinimumSpend > 0m ? $"Đơn từ {Money.Format(r.MinimumSpend)}" : "Không điều kiện tối thiểu",
                r.IsActive,
                r.IsActive ? "Đang bật" : "Đang tắt",
                r.IsActive ? "Tắt" : "Bật",
                r)).ToImmutableList(), ct);

            await Coupons.UpdateAsync(_ => _rawCoupons.Select(c => new CouponRow(
                c.Id,
                c.Code,
                c.Label,
                c.Kind == PriceAdjustmentKind.Percentage ? $"Giảm {c.Value:0.##}%" : $"Giảm {Money.Format(c.Value)}",
                c.UsageLimit == 0 ? $"Đã dùng {c.Used}" : $"Đã dùng {c.Used}/{c.UsageLimit}",
                $"{c.StartsAt.LocalDateTime:dd/MM HH:mm} – {c.EndsAt.LocalDateTime:dd/MM HH:mm}",
                c.Combinable,
                c.IsActive,
                c.IsActive ? "Đang bật" : "Đang tắt",
                c.IsActive ? "Tắt" : "Bật",
                c)).ToImmutableList(), ct);

            await StackingGroupChoices.UpdateAsync(_ => BuildStackingGroupChoices(includeCustom: true).ToImmutableList(), ct);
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

    public async ValueTask NewPromotionAsync(CancellationToken ct = default)
    {
        _editingPromoId = null;
        await ClearPromotionErrorsAsync(ct);
        await PromotionEditorTitle.UpdateAsync(_ => "Thêm khuyến mãi", ct);
        await PromoLabelInput.UpdateAsync(_ => string.Empty, ct);
        await PromoKindInput.UpdateAsync(_ => nameof(PriceAdjustmentKind.Percentage), ct);
        await PromoValueInput.UpdateAsync(_ => "10", ct);
        await PromoMinimumSpendInput.UpdateAsync(_ => "0", ct);
        await PromoPriorityInput.UpdateAsync(_ => "0", ct);
        await PromoStartsDateInput.UpdateAsync(_ => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await PromoStartsTimeInput.UpdateAsync(_ => "00:00", ct);
        await PromoEndsDateInput.UpdateAsync(_ => DateTime.Today.AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await PromoEndsTimeInput.UpdateAsync(_ => "23:59", ct);
        await SetStackingGroupAsync("default", ct);
        await PromoVersionInput.UpdateAsync(_ => "1", ct);
        await PromoIsActiveInput.SetAsync(true, ct);
        await PromoCombinableInput.SetAsync(false, ct);
        await IsPromotionEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask EditPromotionAsync(PromotionRuleRow row, CancellationToken ct = default)
    {
        var rule = row.Rule;
        _editingPromoId = rule.Id;
        await ClearPromotionErrorsAsync(ct);
        await PromotionEditorTitle.UpdateAsync(_ => $"Sửa khuyến mãi · {rule.Label}", ct);
        await PromoLabelInput.UpdateAsync(_ => rule.Label, ct);
        await PromoKindInput.UpdateAsync(_ => rule.Kind.ToString(), ct);
        await PromoValueInput.UpdateAsync(_ => rule.Value.ToString("0.##", CultureInfo.InvariantCulture), ct);
        await PromoMinimumSpendInput.UpdateAsync(_ => rule.MinimumSpend.ToString("0", CultureInfo.InvariantCulture), ct);
        await PromoPriorityInput.UpdateAsync(_ => rule.Priority.ToString(CultureInfo.InvariantCulture), ct);
        await PromoStartsDateInput.UpdateAsync(_ => rule.StartsAt.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await PromoStartsTimeInput.UpdateAsync(_ => rule.StartsAt.LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await PromoEndsDateInput.UpdateAsync(_ => rule.EndsAt.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await PromoEndsTimeInput.UpdateAsync(_ => rule.EndsAt.LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await SetStackingGroupAsync(rule.StackingGroup, ct);
        await PromoVersionInput.UpdateAsync(_ => rule.Version.ToString(CultureInfo.InvariantCulture), ct);
        await PromoIsActiveInput.SetAsync(rule.IsActive, ct);
        await PromoCombinableInput.SetAsync(rule.Combinable, ct);
        await IsPromotionEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask UpdateStackingGroupSelectionAsync(string choice, CancellationToken ct = default)
    {
        await PromoStackingGroupChoiceInput.UpdateAsync(_ => choice, ct);
        await IsCustomStackingGroup.SetAsync(choice == CustomStackingGroupValue, ct);
    }

    public async ValueTask ClosePromotionEditorAsync(CancellationToken ct = default)
        => await IsPromotionEditorOpen.SetAsync(false, ct);

    public async ValueTask SavePromotionAsync(CancellationToken ct = default)
    {
        await ClearPromotionErrorsAsync(ct);

        var label = (await PromoLabelInput ?? string.Empty).Trim();
        var kindText = await PromoKindInput ?? nameof(PriceAdjustmentKind.Percentage);
        var valueText = await PromoValueInput ?? string.Empty;
        var minText = await PromoMinimumSpendInput ?? "0";
        var priorityText = await PromoPriorityInput ?? "0";
        var versionText = await PromoVersionInput ?? "1";
        var startsText = $"{await PromoStartsDateInput}T{await PromoStartsTimeInput}";
        var endsText = $"{await PromoEndsDateInput}T{await PromoEndsTimeInput}";
        var groupChoice = await PromoStackingGroupChoiceInput ?? "default";
        var customGroup = await PromoCustomStackingGroupInput ?? string.Empty;
        var isActive = await PromoIsActiveInput;
        var combinable = await PromoCombinableInput;

        var hasError = false;
        if (string.IsNullOrWhiteSpace(label))
        {
            await PromoLabelError.UpdateAsync(_ => "Tên promotion là bắt buộc.", ct);
            hasError = true;
        }
        if (!Enum.TryParse<PriceAdjustmentKind>(kindText, out var kind) || kind == PriceAdjustmentKind.Points)
        {
            await PromoFormError.UpdateAsync(_ => "Loại promotion không hợp lệ.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(valueText, CultureInfo.InvariantCulture, out var value) && !decimal.TryParse(valueText, out value)) || value <= 0m)
        {
            await PromoValueError.UpdateAsync(_ => "Giá trị promotion phải lớn hơn 0.", ct);
            hasError = true;
        }
        else if (kind == PriceAdjustmentKind.Percentage && value > 100m)
        {
            await PromoValueError.UpdateAsync(_ => "Giảm theo phần trăm không được vượt 100%.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(minText, CultureInfo.InvariantCulture, out var minSpend) && !decimal.TryParse(minText, out minSpend))
            || minSpend < 0m || decimal.Truncate(minSpend) != minSpend)
        {
            await PromoMinimumError.UpdateAsync(_ => "Đơn tối thiểu phải là VND nguyên không âm.", ct);
            hasError = true;
        }
        if (!int.TryParse(priorityText, CultureInfo.InvariantCulture, out var priority))
        {
            await PromoPriorityError.UpdateAsync(_ => "Ưu tiên phải là số nguyên.", ct);
            hasError = true;
        }
        if (!int.TryParse(versionText, CultureInfo.InvariantCulture, out var version) || version < 1)
        {
            await PromoVersionError.UpdateAsync(_ => "Phiên bản phải từ 1 trở lên.", ct);
            hasError = true;
        }
        DateTime start = default, end = default;
        if (!DateTime.TryParse(startsText, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)
            || !DateTime.TryParse(endsText, CultureInfo.InvariantCulture, DateTimeStyles.None, out end)
            || end <= start)
        {
            await PromoDateError.UpdateAsync(_ => "Thời gian promotion không hợp lệ.", ct);
            hasError = true;
        }

        var group = groupChoice == CustomStackingGroupValue ? customGroup : groupChoice;
        group = string.IsNullOrWhiteSpace(group) ? "default" : group.Trim();
        if (group.Length > 40)
        {
            await PromoGroupError.UpdateAsync(_ => "Nhóm cộng dồn tối đa 40 ký tự.", ct);
            hasError = true;
        }
        if (hasError) return;

        try
        {
            var rule = new PromotionRule(
                _editingPromoId ?? Guid.NewGuid().ToString("N"),
                label,
                kind,
                value,
                new DateTimeOffset(start),
                new DateTimeOffset(end),
                isActive,
                minSpend,
                group,
                combinable,
                priority,
                version);

            await _promotions.SaveAsync(rule, ct).ConfigureAwait(false);
            await IsPromotionEditorOpen.SetAsync(false, ct);
            await SetFeedbackAsync($"Đã lưu promotion {rule.Label}.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            await PromoFormError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask TogglePromotionAsync(PromotionRuleRow row, CancellationToken ct = default)
    {
        try
        {
            var rule = row.Rule;
            await _promotions.SaveAsync(rule with { IsActive = !rule.IsActive, Version = rule.Version + 1 }, ct).ConfigureAwait(false);
            await SetFeedbackAsync(rule.IsActive ? $"Đã tắt {rule.Label}." : $"Đã bật {rule.Label}.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Coupons
    public async ValueTask NewCouponAsync(CancellationToken ct = default)
    {
        _editingCouponId = null;
        await ClearCouponErrorsAsync(ct);
        await CouponEditorTitle.UpdateAsync(_ => "Thêm coupon", ct);
        await CouponCodeInput.UpdateAsync(_ => string.Empty, ct);
        await CouponLabelInput.UpdateAsync(_ => string.Empty, ct);
        await CouponKindInput.UpdateAsync(_ => nameof(PriceAdjustmentKind.FixedAmount), ct);
        await CouponValueInput.UpdateAsync(_ => "10000", ct);
        await CouponMinimumInput.UpdateAsync(_ => "0", ct);
        await CouponLimitInput.UpdateAsync(_ => "0", ct);
        await CouponStartsDateInput.UpdateAsync(_ => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await CouponStartsTimeInput.UpdateAsync(_ => "00:00", ct);
        await CouponEndsDateInput.UpdateAsync(_ => DateTime.Today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await CouponEndsTimeInput.UpdateAsync(_ => "23:59", ct);
        await CouponCombinableInput.SetAsync(false, ct);
        await IsCouponEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask EditCouponAsync(CouponRow row, CancellationToken ct = default)
    {
        var coupon = row.Coupon;
        _editingCouponId = coupon.Id;
        await ClearCouponErrorsAsync(ct);
        await CouponEditorTitle.UpdateAsync(_ => $"Sửa coupon · {coupon.Code}", ct);
        await CouponCodeInput.UpdateAsync(_ => coupon.Code, ct);
        await CouponLabelInput.UpdateAsync(_ => coupon.Label, ct);
        await CouponKindInput.UpdateAsync(_ => coupon.Kind.ToString(), ct);
        await CouponValueInput.UpdateAsync(_ => coupon.Value.ToString("0", CultureInfo.InvariantCulture), ct);
        await CouponMinimumInput.UpdateAsync(_ => coupon.MinimumSpend.ToString("0", CultureInfo.InvariantCulture), ct);
        await CouponLimitInput.UpdateAsync(_ => coupon.UsageLimit.ToString(CultureInfo.InvariantCulture), ct);
        await CouponStartsDateInput.UpdateAsync(_ => coupon.StartsAt.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await CouponStartsTimeInput.UpdateAsync(_ => coupon.StartsAt.LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await CouponEndsDateInput.UpdateAsync(_ => coupon.EndsAt.LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await CouponEndsTimeInput.UpdateAsync(_ => coupon.EndsAt.LocalDateTime.ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await CouponCombinableInput.SetAsync(coupon.Combinable, ct);
        await IsCouponEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseCouponEditorAsync(CancellationToken ct = default)
        => await IsCouponEditorOpen.SetAsync(false, ct);

    public async ValueTask SaveCouponAsync(CancellationToken ct = default)
    {
        await ClearCouponErrorsAsync(ct);

        var code = Coupon.NormalizeCode(await CouponCodeInput ?? string.Empty);
        var label = (await CouponLabelInput ?? string.Empty).Trim();
        var kindText = await CouponKindInput ?? nameof(PriceAdjustmentKind.FixedAmount);
        var valueText = await CouponValueInput ?? string.Empty;
        var minText = await CouponMinimumInput ?? "0";
        var limitText = await CouponLimitInput ?? "0";
        var startsText = $"{await CouponStartsDateInput}T{await CouponStartsTimeInput}";
        var endsText = $"{await CouponEndsDateInput}T{await CouponEndsTimeInput}";
        var combinable = await CouponCombinableInput;

        var hasError = false;
        if (code.Length < 3)
        {
            await CouponCodeError.UpdateAsync(_ => "Mã coupon phải có ít nhất 3 ký tự.", ct);
            hasError = true;
        }
        if (string.IsNullOrWhiteSpace(label))
        {
            await CouponLabelError.UpdateAsync(_ => "Tên coupon là bắt buộc.", ct);
            hasError = true;
        }
        if (!Enum.TryParse<PriceAdjustmentKind>(kindText, out var kind) || kind == PriceAdjustmentKind.Points)
        {
            await CouponKindError.UpdateAsync(_ => "Loại coupon không hợp lệ.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(valueText, CultureInfo.InvariantCulture, out var value) && !decimal.TryParse(valueText, out value))
            || value <= 0m || decimal.Truncate(value) != value)
        {
            await CouponValueError.UpdateAsync(_ => "Giá trị coupon phải là VND/% nguyên dương.", ct);
            hasError = true;
        }
        else if (kind == PriceAdjustmentKind.Percentage && value > 100m)
        {
            await CouponValueError.UpdateAsync(_ => "Phần trăm không vượt 100%.", ct);
            hasError = true;
        }
        if ((!decimal.TryParse(minText, CultureInfo.InvariantCulture, out var minSpend) && !decimal.TryParse(minText, out minSpend))
            || minSpend < 0m || decimal.Truncate(minSpend) != minSpend)
        {
            await CouponMinimumError.UpdateAsync(_ => "Đơn tối thiểu không hợp lệ.", ct);
            hasError = true;
        }
        if (!int.TryParse(limitText, CultureInfo.InvariantCulture, out var limit) || limit < 0)
        {
            await CouponLimitError.UpdateAsync(_ => "Giới hạn lượt không hợp lệ.", ct);
            hasError = true;
        }
        DateTime start = default, end = default;
        if (!DateTime.TryParse(startsText, CultureInfo.InvariantCulture, DateTimeStyles.None, out start)
            || !DateTime.TryParse(endsText, CultureInfo.InvariantCulture, DateTimeStyles.None, out end)
            || end <= start)
        {
            await CouponDateError.UpdateAsync(_ => "Thời gian coupon không hợp lệ.", ct);
            hasError = true;
        }
        if (hasError) return;

        try
        {
            var existing = _editingCouponId is null ? null : _rawCoupons.FirstOrDefault(c => c.Id == _editingCouponId);
            var stored = new Coupon(
                _editingCouponId ?? Guid.NewGuid().ToString("N"),
                code,
                label,
                kind,
                value,
                new DateTimeOffset(start),
                new DateTimeOffset(end),
                existing?.IsActive ?? true,
                minSpend,
                limit,
                existing?.Used ?? 0,
                combinable,
                (existing?.Version ?? 0) + 1);

            await _coupons.SaveAsync(stored, ct).ConfigureAwait(false);
            await IsCouponEditorOpen.SetAsync(false, ct);
            await SetFeedbackAsync($"Đã lưu coupon {code}.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            if (ex.Message.StartsWith("Mã coupon", StringComparison.OrdinalIgnoreCase))
                await CouponCodeError.UpdateAsync(_ => ex.Message, ct);
            else
                await CouponFormError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask ToggleCouponAsync(CouponRow row, CancellationToken ct = default)
    {
        try
        {
            var coupon = row.Coupon;
            await _coupons.SaveAsync(coupon with { IsActive = !coupon.IsActive, Version = coupon.Version + 1 }, ct).ConfigureAwait(false);
            await SetFeedbackAsync(coupon.IsActive ? $"Đã tắt coupon {coupon.Code}." : $"Đã bật coupon {coupon.Code}.", isError: false, ct);
            await LoadAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    private async Task SetStackingGroupAsync(string? group, CancellationToken ct)
    {
        var clean = string.IsNullOrWhiteSpace(group) ? "default" : group.Trim();
        var known = BuildStackingGroupChoices(includeCustom: false).Any(c => string.Equals(c.Id, clean, StringComparison.OrdinalIgnoreCase));
        await PromoStackingGroupChoiceInput.UpdateAsync(_ => known ? clean : CustomStackingGroupValue, ct);
        await PromoCustomStackingGroupInput.UpdateAsync(_ => known ? string.Empty : clean, ct);
        await IsCustomStackingGroup.SetAsync(!known, ct);
    }

    private IReadOnlyList<PromotionChoiceItem> BuildStackingGroupChoices(bool includeCustom)
    {
        var choices = new List<PromotionChoiceItem>
        {
            new("default", "Mặc định"),
            new("happy-hour", "Happy hour"),
            new("member", "Thành viên"),
            new("bill", "Hóa đơn"),
            new("coupon", "Coupon")
        };

        foreach (var g in _rawRules.Select(r => r.StackingGroup).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(g => g))
        {
            if (choices.All(c => !string.Equals(c.Id, g, StringComparison.OrdinalIgnoreCase)))
                choices.Add(new PromotionChoiceItem(g, g));
        }
        if (includeCustom) choices.Add(new PromotionChoiceItem(CustomStackingGroupValue, "Tùy chỉnh…"));
        return choices;
    }

    private async Task ClearPromotionErrorsAsync(CancellationToken ct)
    {
        await PromoFormError.UpdateAsync(_ => string.Empty, ct);
        await PromoLabelError.UpdateAsync(_ => string.Empty, ct);
        await PromoValueError.UpdateAsync(_ => string.Empty, ct);
        await PromoMinimumError.UpdateAsync(_ => string.Empty, ct);
        await PromoPriorityError.UpdateAsync(_ => string.Empty, ct);
        await PromoVersionError.UpdateAsync(_ => string.Empty, ct);
        await PromoDateError.UpdateAsync(_ => string.Empty, ct);
        await PromoGroupError.UpdateAsync(_ => string.Empty, ct);
    }

    private async Task ClearCouponErrorsAsync(CancellationToken ct)
    {
        await CouponFormError.UpdateAsync(_ => string.Empty, ct);
        await CouponCodeError.UpdateAsync(_ => string.Empty, ct);
        await CouponLabelError.UpdateAsync(_ => string.Empty, ct);
        await CouponKindError.UpdateAsync(_ => string.Empty, ct);
        await CouponValueError.UpdateAsync(_ => string.Empty, ct);
        await CouponMinimumError.UpdateAsync(_ => string.Empty, ct);
        await CouponLimitError.UpdateAsync(_ => string.Empty, ct);
        await CouponDateError.UpdateAsync(_ => string.Empty, ct);
    }

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
