namespace Pos.Core;

public enum SalesChannel { Takeaway, DineIn, Delivery }
public enum PricingRuleStatus { Draft, Published, Archived }
public enum ServiceChargeKind { Percentage, FixedAmount }
public enum ServiceChargeVatTreatment { Taxable, NonTaxable }

public sealed record ProductPrice(string ProductId, decimal UnitPrice);

public sealed record PriceBook(
    string Id,
    string Code,
    string Name,
    IReadOnlyList<SalesChannel> Channels,
    IReadOnlyList<ProductPrice> Prices,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset EffectiveTo,
    string TimeZoneId,
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    int Priority = 0,
    string BranchId = "*",
    PricingRuleStatus Status = PricingRuleStatus.Draft,
    int Version = 1,
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default,
    string Note = "")
{
    public bool CrossesMidnight => EndsAt <= StartsAt;
}

public sealed record ServiceChargeRule(
    string Id,
    string Code,
    string Name,
    IReadOnlyList<SalesChannel> Channels,
    ServiceChargeKind Kind,
    decimal Value,
    ServiceChargeVatTreatment VatTreatment,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset EffectiveTo,
    string TimeZoneId,
    IReadOnlyList<DayOfWeek> DaysOfWeek,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    decimal MinimumSpend = 0m,
    int Priority = 0,
    string BranchId = "*",
    string StackingGroup = "service",
    bool Combinable = false,
    PricingRuleStatus Status = PricingRuleStatus.Draft,
    int Version = 1,
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default,
    string Note = "")
{
    public bool CrossesMidnight => EndsAt <= StartsAt;
}

public sealed record AppliedPriceRuleSnapshot(
    string RuleId, string RuleCode, string RuleName, int RuleVersion, int Priority,
    string ProductId, decimal CatalogUnitPrice, decimal AppliedUnitPrice,
    SalesChannel Channel, string BranchId, DateTimeOffset EvaluatedAt);

public sealed record AppliedServiceChargeSnapshot(
    string RuleId, string RuleCode, string RuleName, int RuleVersion, int Priority,
    ServiceChargeKind Kind, decimal RequestedValue, decimal Amount,
    ServiceChargeVatTreatment VatTreatment, SalesChannel Channel, string BranchId,
    DateTimeOffset EvaluatedAt);

public sealed record PriceOverrideSnapshot(
    string Id, string ProductId, decimal BeforeUnitPrice, decimal AfterUnitPrice,
    string Reason, string ActorId, string ActorName, DateTimeOffset CreatedAt,
    string? ApprovedById = null, string? ApprovedByName = null);

public sealed record PricingConflict(
    string ScopeKey,
    string WinnerRuleId,
    IReadOnlyList<string> CandidateRuleIds,
    string Resolution);

public sealed record PricingPreview(
    IReadOnlyList<AppliedPriceRuleSnapshot> Prices,
    IReadOnlyList<AppliedServiceChargeSnapshot> ServiceCharges,
    IReadOnlyList<PricingConflict> Conflicts,
    decimal BaseSubtotal,
    decimal PricedSubtotal,
    decimal DiscountTotal,
    decimal ServiceChargeTotal,
    decimal TaxableServiceChargeTotal,
    decimal Tax,
    decimal Total,
    string CalculationOrder = "BasePrice -> ScheduledPrice -> Discount -> ServiceCharge -> VAT");

public sealed record PricingAuditEvent(
    string Id, string Action, string RuleType, string RuleId, int RuleVersion,
    string ActorId, string ActorName, DateTimeOffset Timestamp, string Reason,
    string SafeSummary);

public interface IPricingStore
{
    Task<IReadOnlyList<PriceBook>> PriceBooksAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ServiceChargeRule>> ServiceChargesAsync(CancellationToken cancellationToken = default);
    Task SavePriceBookAsync(PriceBook rule, UserAccount actor, string reason, CancellationToken cancellationToken = default);
    Task SaveServiceChargeAsync(ServiceChargeRule rule, UserAccount actor, string reason, CancellationToken cancellationToken = default);
    Task AppendAuditAsync(PricingAuditEvent auditEvent, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PricingAuditEvent>> AuditAsync(int limit = 100, CancellationToken cancellationToken = default);
}

public static class PricingRules
{
    public static PriceBook Validate(PriceBook rule)
    {
        ValidateCommon(rule.Id, rule.Code, rule.Name, rule.Channels, rule.EffectiveFrom, rule.EffectiveTo,
            rule.TimeZoneId, rule.DaysOfWeek, rule.StartsAt, rule.EndsAt, rule.Version);
        if (rule.Prices.Count == 0) throw new InvalidOperationException("Bảng giá phải có ít nhất một món.");
        if (rule.Prices.Any(x => string.IsNullOrWhiteSpace(x.ProductId) || !WholeVnd(x.UnitPrice)))
            throw new InvalidOperationException("Giá món phải là VND nguyên không âm.");
        if (rule.Prices.GroupBy(x => x.ProductId.Trim(), StringComparer.Ordinal).Any(x => x.Count() > 1))
            throw new InvalidOperationException("Một món không được lặp trong cùng bảng giá.");
        return rule with
        {
            Id = rule.Id.Trim(), Code = NormalizeCode(rule.Code), Name = rule.Name.Trim(), BranchId = NormalizeBranch(rule.BranchId),
            Channels = rule.Channels.Distinct().Order().ToList(), DaysOfWeek = rule.DaysOfWeek.Distinct().Order().ToList(),
            Prices = rule.Prices.Select(x => x with { ProductId = x.ProductId.Trim() }).OrderBy(x => x.ProductId, StringComparer.Ordinal).ToList(),
            Note = rule.Note.Trim()
        };
    }

    public static ServiceChargeRule Validate(ServiceChargeRule rule)
    {
        ValidateCommon(rule.Id, rule.Code, rule.Name, rule.Channels, rule.EffectiveFrom, rule.EffectiveTo,
            rule.TimeZoneId, rule.DaysOfWeek, rule.StartsAt, rule.EndsAt, rule.Version);
        if (rule.Kind == ServiceChargeKind.Percentage && (rule.Value <= 0m || rule.Value > 100m || decimal.Round(rule.Value, 2) != rule.Value))
            throw new InvalidOperationException("Tỷ lệ phụ thu phải lớn hơn 0, không quá 100% và tối đa 2 chữ số thập phân.");
        if (rule.Kind == ServiceChargeKind.FixedAmount && !PositiveWholeVnd(rule.Value))
            throw new InvalidOperationException("Phụ thu cố định phải là VND nguyên dương.");
        if (!WholeVnd(rule.MinimumSpend)) throw new InvalidOperationException("Đơn tối thiểu phải là VND nguyên không âm.");
        if (string.IsNullOrWhiteSpace(rule.StackingGroup)) throw new InvalidOperationException("Nhóm xung đột phụ thu là bắt buộc.");
        return rule with
        {
            Id = rule.Id.Trim(), Code = NormalizeCode(rule.Code), Name = rule.Name.Trim(), BranchId = NormalizeBranch(rule.BranchId),
            StackingGroup = rule.StackingGroup.Trim(), Channels = rule.Channels.Distinct().Order().ToList(),
            DaysOfWeek = rule.DaysOfWeek.Distinct().Order().ToList(), Note = rule.Note.Trim()
        };
    }

    public static bool IsEffective(DateTimeOffset now, DateTimeOffset from, DateTimeOffset to, string timeZoneId,
        IReadOnlyList<DayOfWeek> days, TimeOnly startsAt, TimeOnly endsAt)
    {
        if (now < from || now >= to) return false;
        var zone = ResolveTimeZone(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var time = TimeOnly.FromDateTime(local.DateTime);
        var crosses = endsAt <= startsAt;
        var scheduleDay = crosses && time < endsAt ? local.DayOfWeek.Previous() : local.DayOfWeek;
        var dayMatches = days.Count == 0 || days.Contains(scheduleDay);
        var timeMatches = crosses ? time >= startsAt || time < endsAt : time >= startsAt && time < endsAt;
        return dayMatches && timeMatches;
    }

    public static IReadOnlyList<PricingConflict> PreviewConflicts(
        IReadOnlyList<PriceBook> priceBooks, IReadOnlyList<ServiceChargeRule> serviceCharges)
    {
        var conflicts = new List<PricingConflict>();
        var books = priceBooks.Select(Validate).Where(x => x.Status != PricingRuleStatus.Archived).ToList();
        foreach (var productGroup in books.SelectMany(book => book.Prices.Select(price => (Book: book, price.ProductId)))
            .GroupBy(x => x.ProductId, StringComparer.Ordinal))
        {
            var candidates = productGroup.Select(x => x.Book).DistinctBy(x => x.Id).WherePairOverlaps().ToList();
            foreach (var pair in candidates)
            {
                var ordered = new[] { pair.Left, pair.Right }.OrderByDescending(x => x.Priority)
                    .ThenByDescending(x => x.BranchId != "*").ThenByDescending(x => x.EffectiveFrom)
                    .ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
                conflicts.Add(new(productGroup.Key, ordered[0].Id, ordered.Select(x => x.Id).ToList(),
                    "Priority > branch specificity > effective-from > stable rule ID"));
            }
        }
        var charges = serviceCharges.Select(Validate).Where(x => x.Status != PricingRuleStatus.Archived).ToList();
        foreach (var group in charges.GroupBy(x => x.StackingGroup, StringComparer.OrdinalIgnoreCase))
        foreach (var pair in group.WherePairOverlaps())
        {
            var ordered = new[] { pair.Left, pair.Right }.OrderByDescending(x => x.Priority)
                .ThenByDescending(x => x.BranchId != "*").ThenByDescending(x => x.EffectiveFrom)
                .ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
            conflicts.Add(new($"service:{group.Key}", ordered[0].Id, ordered.Select(x => x.Id).ToList(),
                ordered.All(x => x.Combinable) ? "Combinable rules apply" : "Highest deterministic priority wins"));
        }
        return conflicts;
    }

    public static TimeZoneInfo ResolveTimeZone(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("Múi giờ là bắt buộc.");
        try { return TimeZoneInfo.FindSystemTimeZoneById(id.Trim()); }
        catch (TimeZoneNotFoundException) { throw new InvalidOperationException("Múi giờ không được hệ thống hỗ trợ."); }
        catch (InvalidTimeZoneException) { throw new InvalidOperationException("Múi giờ không hợp lệ."); }
    }

    public static string NormalizeCode(string value)
    {
        var code = string.Join("", (value ?? "").Trim().ToUpperInvariant().Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
        if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Mã rule là bắt buộc.");
        return code;
    }

    private static void ValidateCommon(string id, string code, string name, IReadOnlyList<SalesChannel> channels,
        DateTimeOffset from, DateTimeOffset to, string timeZoneId, IReadOnlyList<DayOfWeek> days,
        TimeOnly startsAt, TimeOnly endsAt, int version)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("ID rule là bắt buộc.");
        _ = NormalizeCode(code);
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Tên rule là bắt buộc.");
        if (channels.Count == 0) throw new InvalidOperationException("Phải chọn ít nhất một kênh bán.");
        if (to <= from) throw new InvalidOperationException("Khoảng hiệu lực phải có thời điểm kết thúc sau bắt đầu.");
        if (startsAt == endsAt) throw new InvalidOperationException("Khung giờ không được có độ dài 0 phút.");
        if (days.Any(x => !Enum.IsDefined(x))) throw new InvalidOperationException("Ngày áp dụng không hợp lệ.");
        if (version < 1) throw new InvalidOperationException("Phiên bản rule không hợp lệ.");
        _ = ResolveTimeZone(timeZoneId);
    }

    private static IEnumerable<(T Left, T Right)> WherePairOverlaps<T>(this IEnumerable<T> source) where T : class
    {
        var items = source.ToList();
        for (var i = 0; i < items.Count; i++)
        for (var j = i + 1; j < items.Count; j++)
        {
            var left = items[i]; var right = items[j];
            var overlaps = (left, right) switch
            {
                (PriceBook a, PriceBook b) => a.EffectiveFrom < b.EffectiveTo && b.EffectiveFrom < a.EffectiveTo
                    && a.Channels.Intersect(b.Channels).Any() && (a.BranchId == "*" || b.BranchId == "*" || a.BranchId == b.BranchId)
                    && ScheduleOverlaps(a.DaysOfWeek, a.StartsAt, a.EndsAt, b.DaysOfWeek, b.StartsAt, b.EndsAt),
                (ServiceChargeRule a, ServiceChargeRule b) => a.EffectiveFrom < b.EffectiveTo && b.EffectiveFrom < a.EffectiveTo
                    && a.Channels.Intersect(b.Channels).Any() && (a.BranchId == "*" || b.BranchId == "*" || a.BranchId == b.BranchId)
                    && ScheduleOverlaps(a.DaysOfWeek, a.StartsAt, a.EndsAt, b.DaysOfWeek, b.StartsAt, b.EndsAt),
                _ => false
            };
            if (overlaps) yield return (left, right);
        }
    }

    private static bool ScheduleOverlaps(IReadOnlyList<DayOfWeek> leftDays, TimeOnly leftStart, TimeOnly leftEnd,
        IReadOnlyList<DayOfWeek> rightDays, TimeOnly rightStart, TimeOnly rightEnd)
    {
        var left = ScheduleMinutes(leftDays, leftStart, leftEnd);
        var right = ScheduleMinutes(rightDays, rightStart, rightEnd);
        return left.Overlaps(right);
    }

    private static HashSet<int> ScheduleMinutes(IReadOnlyList<DayOfWeek> days, TimeOnly start, TimeOnly end)
    {
        var result = new HashSet<int>();
        var scheduleDays = days.Count == 0 ? Enum.GetValues<DayOfWeek>() : days;
        var startMinute = start.Hour * 60 + start.Minute;
        var endMinute = end.Hour * 60 + end.Minute;
        var duration = (endMinute - startMinute + 1440) % 1440;
        foreach (var day in scheduleDays)
        for (var offset = 0; offset < duration; offset++)
            result.Add(((int)day * 1440 + startMinute + offset) % (7 * 1440));
        return result;
    }

    private static string NormalizeBranch(string value) => string.IsNullOrWhiteSpace(value) ? "*" : value.Trim();
    private static bool WholeVnd(decimal value) => value >= 0m && decimal.Truncate(value) == value;
    private static bool PositiveWholeVnd(decimal value) => value > 0m && decimal.Truncate(value) == value;
    private static DayOfWeek Previous(this DayOfWeek day) => day == DayOfWeek.Sunday ? DayOfWeek.Saturday : (DayOfWeek)((int)day - 1);
}

public static class PricingEngine
{
    public static PricingPreview Evaluate(Cart cart, IReadOnlyList<PriceBook> priceBooks,
        IReadOnlyList<ServiceChargeRule> serviceCharges, SalesChannel channel, string branchId,
        DateTimeOffset now, decimal? discountTotal = null)
    {
        var branch = string.IsNullOrWhiteSpace(branchId) ? "*" : branchId.Trim();
        var prices = new List<AppliedPriceRuleSnapshot>();
        var conflicts = new List<PricingConflict>();
        foreach (var line in cart.Lines)
        {
            var candidates = priceBooks.Select(PricingRules.Validate)
                .Where(x => x.Status == PricingRuleStatus.Published && x.Channels.Contains(channel)
                    && BranchMatches(x.BranchId, branch)
                    && PricingRules.IsEffective(now, x.EffectiveFrom, x.EffectiveTo, x.TimeZoneId, x.DaysOfWeek, x.StartsAt, x.EndsAt))
                .Select(x => (Rule: x, Price: x.Prices.FirstOrDefault(p => p.ProductId == line.Product.Id)))
                .Where(x => x.Price is not null)
                .OrderByDescending(x => x.Rule.Priority)
                .ThenByDescending(x => x.Rule.BranchId == branch)
                .ThenByDescending(x => x.Rule.EffectiveFrom)
                .ThenBy(x => x.Rule.Id, StringComparer.Ordinal)
                .ToList();
            if (candidates.Count == 0) continue;
            var winner = candidates[0];
            prices.Add(new(winner.Rule.Id, winner.Rule.Code, winner.Rule.Name, winner.Rule.Version, winner.Rule.Priority,
                line.Product.Id, line.Product.Price, winner.Price!.UnitPrice, channel, branch, now));
            if (candidates.Count > 1)
                conflicts.Add(new(line.Product.Id, winner.Rule.Id, candidates.Select(x => x.Rule.Id).ToList(),
                    "Priority > branch specificity > effective-from > stable rule ID"));
        }

        var pricedSubtotal = cart.Lines.Sum(line =>
        {
            if (line.PriceOverride is not null)
                return line.PriceOverride.AfterUnitPrice * line.Quantity;
            var basePrice = prices.FirstOrDefault(x => x.ProductId == line.Product.Id)?.AppliedUnitPrice
                ?? line.OverrideUnitPrice ?? line.Product.Price;
            var options = line.IsCombo ? line.ComboComponents.Sum(x => x.PriceAdjustment) : line.SelectedOptions.Sum(x => x.PriceAdjustment);
            return (basePrice + options) * line.Quantity;
        });
        var discount = Math.Clamp(discountTotal ?? cart.DiscountTotal, 0m, pricedSubtotal);
        var net = pricedSubtotal - discount;
        var eligibleCharges = serviceCharges.Select(PricingRules.Validate)
            .Where(x => cart.Lines.Count > 0 && x.Status == PricingRuleStatus.Published && x.Channels.Contains(channel)
                && BranchMatches(x.BranchId, branch) && net >= x.MinimumSpend
                && PricingRules.IsEffective(now, x.EffectiveFrom, x.EffectiveTo, x.TimeZoneId, x.DaysOfWeek, x.StartsAt, x.EndsAt))
            .OrderByDescending(x => x.Priority).ThenByDescending(x => x.BranchId == branch)
            .ThenByDescending(x => x.EffectiveFrom).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
        var charges = new List<AppliedServiceChargeSnapshot>();
        foreach (var group in eligibleCharges.GroupBy(x => x.StackingGroup, StringComparer.OrdinalIgnoreCase))
        {
            var ordered = group.ToList();
            var selected = ordered[0].Combinable ? ordered.Where(x => x.Combinable) : ordered.Take(1);
            foreach (var rule in selected)
            {
                var amount = rule.Kind == ServiceChargeKind.Percentage
                    ? DiscountCalculator.RoundVnd(net * rule.Value / 100m)
                    : rule.Value;
                if (amount <= 0m) continue;
                charges.Add(new(rule.Id, rule.Code, rule.Name, rule.Version, rule.Priority, rule.Kind, rule.Value,
                    amount, rule.VatTreatment, channel, branch, now));
            }
        }
        foreach (var group in eligibleCharges.GroupBy(x => x.StackingGroup, StringComparer.OrdinalIgnoreCase).Where(x => x.Count() > 1))
        {
            var winner = group.First();
            conflicts.Add(new($"service:{group.Key}", winner.Id, group.Select(x => x.Id).ToList(),
                winner.Combinable ? "Combinable rules apply in deterministic order" : "Highest deterministic priority wins"));
        }
        var serviceTotal = charges.Sum(x => x.Amount);
        var taxableService = charges.Where(x => x.VatTreatment == ServiceChargeVatTreatment.Taxable).Sum(x => x.Amount);
        // One aggregate VAT amount under the cart's captured policy: added (exclusive) or extracted (inclusive).
        var tax = Vat.Compute(net + taxableService, cart.VatRate, cart.VatMode);
        return new(prices, charges, conflicts,
            cart.Lines.Sum(x => (x.OverrideUnitPrice ?? x.Product.Price) * x.Quantity), pricedSubtotal, discount,
            serviceTotal, taxableService, tax, net + serviceTotal + Vat.AddedToTotal(tax, cart.VatMode));
    }

    private static bool BranchMatches(string ruleBranch, string branch) => ruleBranch == "*" || string.Equals(ruleBranch, branch, StringComparison.OrdinalIgnoreCase);
}
