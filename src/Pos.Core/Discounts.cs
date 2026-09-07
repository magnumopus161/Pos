namespace Pos.Core;

public enum PriceAdjustmentSource { Manual, Coupon, Promotion, Loyalty }
public enum PriceAdjustmentKind { Percentage, FixedAmount, Points }

public sealed record AdjustmentAllocation(string AdjustmentId, string LineId, decimal Amount, decimal TaxableBaseEffect);

public sealed record PriceAdjustment(
    string Id,
    PriceAdjustmentSource Source,
    PriceAdjustmentKind Kind,
    string Label,
    decimal RequestedValue,
    decimal Amount,
    string Reason = "",
    string? ActorId = null,
    string ActorName = "",
    string? ApproverId = null,
    string ApproverName = "",
    string? RuleId = null,
    int RuleVersion = 0,
    string? CouponCodeMasked = null,
    IReadOnlyList<AdjustmentAllocation>? Allocations = null)
{
    public IReadOnlyList<AdjustmentAllocation> Allocations { get; init; } = Allocations ?? [];
}

public sealed record CustomerSnapshot(string Id, string DisplayName, string MaskedPhone, string TierName);

public enum CustomerStatus { Active, Inactive }
public sealed record CustomerTier(string Id, string Name);
public sealed record Customer(
    string Id,
    string NormalizedPhone,
    string DisplayName,
    string TierName,
    CustomerStatus Status = CustomerStatus.Active,
    DateTimeOffset CreatedAt = default,
    DateTimeOffset UpdatedAt = default,
    string Email = "",
    DateOnly? Birthday = null,
    string Note = "")
{
    public CustomerSnapshot ToSnapshot() => new(Id, DisplayName, CustomerPrivacy.MaskPhone(NormalizedPhone), TierName);
}

public sealed record CustomerPurchaseSummary(string CustomerId, int OrderCount, decimal TotalSpend, DateTimeOffset? LastPurchasedAt);
public sealed record CustomerPurchaseHistory(CustomerPurchaseSummary Summary, IReadOnlyList<Order> Orders);

public sealed class CustomerPurchaseHistoryService(IOrderStore orders)
{
    public async Task<CustomerPurchaseHistory> LoadAsync(string customerId, int limit = 100)
    {
        if (string.IsNullOrWhiteSpace(customerId)) throw new InvalidOperationException("Thiếu khách hàng cần xem lịch sử.");
        var purchases = await orders.ByCustomerAsync(customerId.Trim(), Math.Clamp(limit, 1, 500));
        return new(new(customerId.Trim(), purchases.Count, purchases.Sum(order => order.Total),
            purchases.Count == 0 ? null : purchases.Max(order => order.PlacedAt)), purchases);
    }
}

public sealed record CustomerLookupResult(CustomerSnapshot Snapshot, int AvailablePoints);

public static class CustomerPrivacy
{
    public static string NormalizePhone(string phone)
    {
        var digits = string.Join("", (phone ?? string.Empty).Where(char.IsDigit));
        if (digits.StartsWith("84", StringComparison.Ordinal) && digits.Length >= 10) digits = "0" + digits[2..];
        if (!digits.StartsWith('0') && digits.Length == 9) digits = "0" + digits;
        return digits;
    }

    public static string MaskPhone(string phone)
    {
        var normalized = NormalizePhone(phone);
        return normalized.Length <= 3 ? "***" : $"***{normalized[^3..]}";
    }

    public static string MaskEmail(string email)
    {
        var normalized = (email ?? string.Empty).Trim();
        var at = normalized.IndexOf('@');
        if (at <= 0) return string.IsNullOrEmpty(normalized) ? "" : "***";
        return normalized[0] + "***" + normalized[at..];
    }
}

public interface ICustomerStore
{
    Task<IReadOnlyList<Customer>> AllAsync(CancellationToken cancellationToken = default);
    Task<Customer?> FindByIdAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Customer>> SearchAsync(string normalizedPhoneOrNameFragment, int limit = 5, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Customer>> SearchByPhoneAsync(string normalizedFragment, int limit = 5, CancellationToken cancellationToken = default);
    Task SaveAsync(Customer customer, CancellationToken cancellationToken = default);
    Task ArchiveAsync(string id, CancellationToken cancellationToken = default);
}

public sealed class InMemoryCustomerStore(IEnumerable<Customer>? customers = null) : ICustomerStore
{
    private readonly List<Customer> _customers = customers?.ToList() ?? [];

    public void Add(Customer customer)
    {
        if (string.IsNullOrWhiteSpace(customer.NormalizedPhone)) throw new ArgumentException("Số điện thoại không hợp lệ.", nameof(customer));
        if (_customers.Any(item => string.Equals(item.NormalizedPhone, customer.NormalizedPhone, StringComparison.Ordinal)))
            throw new InvalidOperationException("Số điện thoại thành viên đã tồn tại.");
        _customers.Add(customer);
    }

    public Task<IReadOnlyList<Customer>> AllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Customer>>([.. _customers.OrderBy(customer => customer.DisplayName, StringComparer.CurrentCultureIgnoreCase)]);

    public Task<Customer?> FindByIdAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_customers.FirstOrDefault(customer => string.Equals(customer.Id, id, StringComparison.Ordinal)));

    public Task<IReadOnlyList<Customer>> SearchAsync(string normalizedPhoneOrNameFragment, int limit = 5, CancellationToken cancellationToken = default)
    {
        var query = normalizedPhoneOrNameFragment.Trim();
        if (query.Length < 2) throw new InvalidOperationException("Vui lòng nhập ít nhất 2 ký tự hoặc 3 chữ số để tìm khách hàng.");
        var normalizedPhone = CustomerPrivacy.NormalizePhone(query);
        IReadOnlyList<Customer> results = _customers
            .Where(customer => customer.Status == CustomerStatus.Active)
            .Where(customer => (normalizedPhone.Length >= 3 && customer.NormalizedPhone.Contains(normalizedPhone, StringComparison.Ordinal))
                || customer.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(customer => customer.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Take(Math.Clamp(limit, 1, 20))
            .ToList();
        return Task.FromResult(results);
    }

    public Task<IReadOnlyList<Customer>> SearchByPhoneAsync(string normalizedFragment, int limit = 5, CancellationToken cancellationToken = default)
    {
        if (normalizedFragment.Length < 3) throw new InvalidOperationException("Vui lòng nhập ít nhất 3 chữ số để tìm khách hàng.");
        return SearchAsync(normalizedFragment, limit, cancellationToken);
    }

    public Task SaveAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        var normalized = CustomerPrivacy.NormalizePhone(customer.NormalizedPhone);
        if (normalized.Length < 3) throw new InvalidOperationException("Số điện thoại khách hàng không hợp lệ.");
        if (_customers.Any(item => item.Id != customer.Id && string.Equals(item.NormalizedPhone, normalized, StringComparison.Ordinal)))
            throw new InvalidOperationException("Số điện thoại thành viên đã tồn tại.");
        var now = DateTimeOffset.Now;
        var index = _customers.FindIndex(item => item.Id == customer.Id);
        var stored = customer with { Id = string.IsNullOrWhiteSpace(customer.Id) ? Guid.NewGuid().ToString("N") : customer.Id, NormalizedPhone = normalized, CreatedAt = customer.CreatedAt == default ? now : customer.CreatedAt, UpdatedAt = now };
        if (index >= 0) _customers[index] = stored;
        else _customers.Add(stored);
        return Task.CompletedTask;
    }

    public Task ArchiveAsync(string id, CancellationToken cancellationToken = default)
    {
        var index = _customers.FindIndex(customer => customer.Id == id);
        if (index >= 0) _customers[index] = _customers[index] with { Status = CustomerStatus.Inactive, UpdatedAt = DateTimeOffset.Now };
        return Task.CompletedTask;
    }
}

public interface ILoyaltyBalanceReader
{
    Task<int> AvailablePointsAsync(string customerId, CancellationToken cancellationToken = default);
}

public sealed class ManagerApprovalService(IUserStore users, IPasswordHasher passwords)
{
    public const string GenericApprovalFailure = "Thông tin quản lý không hợp lệ hoặc không đủ quyền duyệt.";

    public async Task<UserAccount> ApproveAsync(string username, string password, PosPermission requiredPermission,
        CancellationToken cancellationToken = default)
    {
        var validation = AuthSession.ValidateLoginInput(username, password);
        if (validation is not null) throw new UnauthorizedAccessException(GenericApprovalFailure);
        var account = await users.FindByUsernameAsync(AccessPolicy.NormalizeUsername(username));
        if (account?.IsActive != true || !account.RoleIsActive || !account.Permissions.Contains(requiredPermission) ||
            !passwords.Verify(password, account.PasswordHash))
            throw new UnauthorizedAccessException(GenericApprovalFailure);
        return account;
    }
}

public sealed class CustomerLookupService(ICustomerStore store, ILoyaltyBalanceReader ledger)
{
    public async Task<IReadOnlyList<CustomerLookupResult>> SearchAsync(string phoneFragment, UserAccount actor, CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PosPermission.CustomersLookup))
            throw new UnauthorizedAccessException("Tài khoản không có quyền tra cứu khách hàng.");
        // Preserve names containing digits; the store normalizes phone queries itself.
        var query = phoneFragment.Trim();
        if (query.Length < 2) throw new InvalidOperationException("Vui lòng nhập ít nhất 2 ký tự hoặc 3 chữ số để tìm khách hàng.");
        var customers = await store.SearchAsync(query, cancellationToken: cancellationToken);
        var results = new List<CustomerLookupResult>();
        foreach (var customer in customers)
            results.Add(new CustomerLookupResult(customer.ToSnapshot(), await ledger.AvailablePointsAsync(customer.Id, cancellationToken)));
        return results;
    }
}

public sealed record PricingQuote(
    string SnapshotKey,
    decimal GrossSubtotal,
    IReadOnlyList<PriceAdjustment> Adjustments,
    decimal DiscountTotal,
    decimal NetSubtotal,
    decimal VatRate,
    decimal Tax,
    decimal GrandTotal,
    CustomerSnapshot? Customer = null)
{
    public static PricingQuote FromCart(Cart cart) => new(
        cart.PaymentSnapshotKey(), cart.Subtotal, cart.Adjustments, cart.DiscountTotal,
        cart.NetSubtotal, cart.VatRate, cart.Tax, cart.Total, cart.CustomerSnapshot);
}

public sealed record Coupon(string Id, string Code, string Label, PriceAdjustmentKind Kind, decimal Value,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsActive = true, decimal MinimumSpend = 0m,
    int UsageLimit = 0, int Used = 0, bool Combinable = false, int Version = 1)
{
    public string NormalizedCode => NormalizeCode(Code);
    public static string NormalizeCode(string code) => string.Join("", (code ?? string.Empty).Trim().ToUpperInvariant().Where(char.IsLetterOrDigit));
}

public enum CouponReservationStatus { Reserved, Consumed, Released, Expired }
public sealed record CouponReservation(string Id, string CouponId, int CouponVersion, string NormalizedCode,
    string OrderCode, string PaymentSessionId, string? CustomerId, string CashierId, string WorkSessionId,
    string IdempotencyKey, DateTimeOffset ReservedAt, DateTimeOffset ExpiresAt, CouponReservationStatus Status = CouponReservationStatus.Reserved);
public sealed record CouponConsumption(string Id, string CouponId, int CouponVersion, string OrderCode,
    string ReservationId, string IdempotencyKey, DateTimeOffset ConsumedAt);

public interface ICouponStore
{
    Task<Coupon?> FindActiveByCodeAsync(string normalizedCode, CancellationToken cancellationToken = default);
    Task<CouponReservation> ReserveAsync(Coupon coupon, string orderCode, string paymentSessionId, string? customerId,
        string cashierId, string workSessionId, string idempotencyKey, DateTimeOffset now, TimeSpan ttl,
        CancellationToken cancellationToken = default);
    Task<CouponConsumption> ConsumeAsync(string reservationId, string orderCode, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<CouponReservation> ReleaseAsync(string reservationId, DateTimeOffset now, CancellationToken cancellationToken = default);
}

public sealed class InMemoryCouponStore(IEnumerable<Coupon>? coupons = null) : ICouponStore
{
    private readonly object _gate = new();
    private readonly List<Coupon> _coupons = coupons?.ToList() ?? [];
    private readonly List<CouponReservation> _reservations = [];
    private readonly List<CouponConsumption> _consumptions = [];

    public IReadOnlyList<CouponReservation> Reservations => _reservations;
    public IReadOnlyList<CouponConsumption> Consumptions => _consumptions;

    public void Add(Coupon coupon)
    {
        lock (_gate)
        {
            if (_coupons.Any(item => string.Equals(item.NormalizedCode, coupon.NormalizedCode, StringComparison.Ordinal)))
                throw new InvalidOperationException("Mã coupon đã tồn tại.");
            _coupons.Add(coupon);
        }
    }

    public Task<Coupon?> FindActiveByCodeAsync(string normalizedCode, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(_coupons.FirstOrDefault(coupon => coupon.IsActive
                && string.Equals(coupon.NormalizedCode, normalizedCode, StringComparison.Ordinal)));
        }
    }

    public Task<CouponReservation> ReserveAsync(Coupon coupon, string orderCode, string paymentSessionId, string? customerId,
        string cashierId, string workSessionId, string idempotencyKey, DateTimeOffset now, TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_reservations.FirstOrDefault(item => item.IdempotencyKey == idempotencyKey) is { } existing) return Task.FromResult(existing);
            if (!coupon.IsActive || now < coupon.StartsAt || now > coupon.EndsAt) throw new InvalidOperationException("Coupon không còn hiệu lực.");
            var consumed = _consumptions.Count(item => item.CouponId == coupon.Id);
            var activeReservations = _reservations.Count(item => item.CouponId == coupon.Id && item.Status == CouponReservationStatus.Reserved && item.ExpiresAt > now);
            if (coupon.UsageLimit > 0 && consumed + activeReservations >= coupon.UsageLimit)
                throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
            var reservation = new CouponReservation(Guid.NewGuid().ToString("N"), coupon.Id, coupon.Version, coupon.NormalizedCode,
                orderCode, paymentSessionId, customerId, cashierId, workSessionId, idempotencyKey, now, now.Add(ttl));
            _reservations.Add(reservation);
            return Task.FromResult(reservation);
        }
    }

    public Task<CouponConsumption> ConsumeAsync(string reservationId, string orderCode, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_consumptions.FirstOrDefault(item => item.IdempotencyKey == idempotencyKey) is { } existing) return Task.FromResult(existing);
            var reservation = _reservations.FirstOrDefault(item => item.Id == reservationId)
                ?? throw new InvalidOperationException("Không tìm thấy reservation coupon.");
            if (reservation.OrderCode != orderCode) throw new InvalidOperationException("Reservation coupon không khớp đơn hàng.");
            if (reservation.Status != CouponReservationStatus.Reserved) throw new InvalidOperationException("Reservation coupon không còn khả dụng.");
            if (reservation.ExpiresAt <= now) throw new InvalidOperationException("Reservation coupon đã hết hạn.");
            var coupon = _coupons.First(item => item.Id == reservation.CouponId);
            if (coupon.UsageLimit > 0 && _consumptions.Count(item => item.CouponId == coupon.Id) >= coupon.UsageLimit)
                throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
            var consumption = new CouponConsumption(Guid.NewGuid().ToString("N"), reservation.CouponId, reservation.CouponVersion,
                orderCode, reservation.Id, idempotencyKey, now);
            _consumptions.Add(consumption);
            ReplaceReservation(reservation with { Status = CouponReservationStatus.Consumed });
            return Task.FromResult(consumption);
        }
    }

    public Task<CouponReservation> ReleaseAsync(string reservationId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var reservation = _reservations.FirstOrDefault(item => item.Id == reservationId)
                ?? throw new InvalidOperationException("Không tìm thấy reservation coupon.");
            if (reservation.Status != CouponReservationStatus.Reserved) return Task.FromResult(reservation);
            var released = reservation with { Status = reservation.ExpiresAt <= now ? CouponReservationStatus.Expired : CouponReservationStatus.Released };
            ReplaceReservation(released);
            return Task.FromResult(released);
        }
    }

    private void ReplaceReservation(CouponReservation updated)
    {
        var index = _reservations.FindIndex(item => item.Id == updated.Id);
        _reservations[index] = updated;
    }
}

public sealed class CouponService(ICouponStore store)
{
    public async Task<(Coupon Coupon, PriceAdjustment Adjustment)> ValidateAsync(Cart cart, string code, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var normalized = Pos.Core.Coupon.NormalizeCode(code);
        if (normalized.Length < 3) throw new InvalidOperationException("Mã coupon không hợp lệ.");
        var coupon = await store.FindActiveByCodeAsync(normalized, cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy coupon hợp lệ.");
        return (coupon, DiscountCalculator.Coupon(cart, coupon, now));
    }

    public Task<CouponReservation> ReserveAsync(Coupon coupon, string orderCode, string paymentSessionId, CustomerSnapshot? customer,
        UserAccount cashier, string workSessionId, string idempotencyKey, DateTimeOffset now, TimeSpan? ttl = null,
        CancellationToken cancellationToken = default) =>
        store.ReserveAsync(coupon, orderCode, paymentSessionId, customer?.Id, cashier.Id, workSessionId,
            idempotencyKey, now, ttl ?? TimeSpan.FromMinutes(15), cancellationToken);
}

public sealed record PromotionRule(string Id, string Label, PriceAdjustmentKind Kind, decimal Value,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsActive = true, decimal MinimumSpend = 0m,
    string StackingGroup = "default", bool Combinable = false, int Priority = 0, int Version = 1);

public interface IPromotionStore
{
    Task<IReadOnlyList<PromotionRule>> ActiveAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PromotionRule>> AllAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PromotionRule>>([]);
    Task SaveAsync(PromotionRule rule, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class InMemoryPromotionStore(IEnumerable<PromotionRule>? rules = null) : IPromotionStore
{
    private readonly List<PromotionRule> _rules = rules?.ToList() ?? [];
    public void Add(PromotionRule rule) => _rules.Add(rule);
    public Task SaveAsync(PromotionRule rule, CancellationToken cancellationToken = default)
    {
        var index = _rules.FindIndex(item => item.Id == rule.Id);
        if (index >= 0) _rules[index] = rule;
        else _rules.Add(rule);
        return Task.CompletedTask;
    }
    public Task<IReadOnlyList<PromotionRule>> AllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PromotionRule>>(_rules.OrderByDescending(rule => rule.IsActive).ThenByDescending(rule => rule.Priority).ThenBy(rule => rule.Label).ToList());
    public Task<IReadOnlyList<PromotionRule>> ActiveAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PromotionRule>>(_rules.Where(rule => rule.IsActive && now >= rule.StartsAt && now <= rule.EndsAt).ToList());
}

public sealed record DiscountAuditEvent(
    string Id,
    string Action,
    string QuoteKey,
    string ActorId,
    string ActorRoleId,
    string WorkSessionId,
    DateTimeOffset Timestamp,
    string Reason = "",
    string? OrderCode = null,
    string? ApproverId = null,
    PriceAdjustmentSource? Source = null,
    string? RuleId = null,
    int RuleVersion = 0,
    decimal BeforeAmount = 0m,
    decimal AfterAmount = 0m,
    string SafeReference = "");

public interface IDiscountAuditStore
{
    Task AppendAsync(DiscountAuditEvent auditEvent, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DiscountAuditEvent>> ByQuoteAsync(string quoteKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DiscountAuditEvent>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default);
}

public sealed class InMemoryDiscountAuditStore : IDiscountAuditStore
{
    private readonly List<DiscountAuditEvent> _events = [];
    public Task AppendAsync(DiscountAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        _events.Add(auditEvent);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DiscountAuditEvent>> ByQuoteAsync(string quoteKey, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DiscountAuditEvent>>(_events.Where(item => item.QuoteKey == quoteKey).OrderBy(item => item.Timestamp).ToList());

    public Task<IReadOnlyList<DiscountAuditEvent>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DiscountAuditEvent>>(_events.Where(item => item.OrderCode == orderCode).OrderBy(item => item.Timestamp).ToList());
}

public sealed class PromotionEvaluationService(IPromotionStore store)
{
    public async Task<IReadOnlyList<PriceAdjustment>> EvaluateAsync(Cart cart, UserAccount actor, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PosPermission.SalesAccess))
            throw new UnauthorizedAccessException("Tài khoản không có quyền xem khuyến mãi bán hàng.");
        if (cart.IsEmpty) return [];
        var eligible = (await store.ActiveAsync(now, cancellationToken))
            .Where(rule => cart.NetSubtotal >= rule.MinimumSpend)
            .OrderByDescending(rule => rule.Priority)
            .ThenBy(rule => rule.Label, StringComparer.CurrentCulture)
            .ToList();
        var appliedGroups = new HashSet<string>(StringComparer.Ordinal);
        var adjustments = new List<PriceAdjustment>();
        foreach (var rule in eligible)
        {
            if (!rule.Combinable && !appliedGroups.Add(rule.StackingGroup)) continue;
            var amount = rule.Kind == PriceAdjustmentKind.Percentage ? DiscountCalculator.RoundVnd(cart.NetSubtotal * rule.Value / 100m) : rule.Value;
            amount = Math.Min(amount, cart.NetSubtotal - adjustments.Sum(adjustment => adjustment.Amount));
            if (amount <= 0m) continue;
            adjustments.Add(DiscountCalculator.Build(cart, PriceAdjustmentSource.Promotion, rule.Kind, rule.Label, rule.Value, amount,
                "Khuyến mãi tự động", null, null, rule.Id, rule.Version));
        }
        return adjustments;
    }
}

public enum LoyaltyEarnBasis { NetSpend, ItemCount }

public sealed record LoyaltyPolicy(decimal EarnPointPerVnd = 0.01m, decimal RedemptionVndPerPoint = 1000m,
    int MinimumRedemptionPoints = 1, int RedemptionStepPoints = 1, int MaximumRedemptionPoints = 0,
    LoyaltyEarnBasis EarnBasis = LoyaltyEarnBasis.NetSpend, int EarnPointsPerItem = 1, int TierPeriodDays = 365)
{
    public int EarnPoints(decimal eligibleNetSpend, int eligibleItemCount) => EarnBasis switch
    {
        LoyaltyEarnBasis.ItemCount => checked(Math.Max(eligibleItemCount, 0) * EarnPointsPerItem),
        _ => (int)decimal.Floor(Math.Max(eligibleNetSpend, 0m) * EarnPointPerVnd),
    };

    public LoyaltyPolicy Validate()
    {
        if (EarnPointPerVnd < 0m) throw new InvalidOperationException("Tỷ lệ tích điểm không được âm.");
        if (EarnPointsPerItem < 0) throw new InvalidOperationException("Điểm mỗi món không được âm.");
        if (TierPeriodDays < 1 || TierPeriodDays > 3660) throw new InvalidOperationException("Kỳ xét hạng phải từ 1 đến 3660 ngày.");
        if (RedemptionVndPerPoint <= 0m) throw new InvalidOperationException("Giá trị đổi điểm phải lớn hơn 0.");
        if (MinimumRedemptionPoints < 1) throw new InvalidOperationException("Điểm đổi tối thiểu phải từ 1.");
        if (RedemptionStepPoints < 1) throw new InvalidOperationException("Bước đổi điểm phải từ 1.");
        if (MaximumRedemptionPoints < 0) throw new InvalidOperationException("Điểm đổi tối đa không được âm.");
        return this;
    }
}

public sealed record LoyaltyTierRule(string Name, decimal MinimumLifetimeSpend, int MinimumLifetimeEarnedPoints);

public static class LoyaltyTierPolicy
{
    public static readonly IReadOnlyList<LoyaltyTierRule> DefaultRules =
    [
        new("Thành viên", 0m, 0),
        new("Silver", 1_000_000m, 1_000),
        new("Gold", 3_000_000m, 3_000),
        new("VIP", 10_000_000m, 10_000),
    ];

    public static string Resolve(decimal lifetimeSpend, int lifetimeEarnedPoints, IReadOnlyList<LoyaltyTierRule>? rules = null) =>
        (rules ?? DefaultRules)
            .Where(rule => lifetimeSpend >= rule.MinimumLifetimeSpend || lifetimeEarnedPoints >= rule.MinimumLifetimeEarnedPoints)
            .OrderByDescending(rule => rule.MinimumLifetimeSpend)
            .ThenByDescending(rule => rule.MinimumLifetimeEarnedPoints)
            .FirstOrDefault()?.Name ?? "Thành viên";
}

public enum LoyaltyLedgerEntryType { Earn, Reserve, Redeem, Release, Reverse, Adjust }
public sealed record LoyaltyLedgerEntry(string Id, string CustomerId, string OrderId, LoyaltyLedgerEntryType Type,
    int Points, decimal MonetaryValue, string IdempotencyKey, string ActorId, string WorkSessionId,
    string Reason, DateTimeOffset CreatedAt);

public interface ILoyaltyLedgerStore : ILoyaltyBalanceReader
{
    Task<IReadOnlyList<LoyaltyLedgerEntry>> EntriesAsync(string customerId, CancellationToken cancellationToken = default);
    Task<int> EarnedPointsAsync(string customerId, DateTimeOffset since, CancellationToken cancellationToken = default);
    Task<LoyaltyLedgerEntry> EarnAsync(string customerId, string orderId, decimal eligibleNetSpend, LoyaltyPolicy policy,
        string actorId, string workSessionId, string idempotencyKey, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<LoyaltyLedgerEntry> ReserveRedemptionAsync(string customerId, string orderId, int points, LoyaltyPolicy policy,
        UserAccount actor, string workSessionId, string idempotencyKey, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<LoyaltyLedgerEntry> CommitRedemptionAsync(LoyaltyLedgerEntry reservation, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<LoyaltyLedgerEntry> ReleaseRedemptionAsync(LoyaltyLedgerEntry reservation, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<LoyaltyLedgerEntry> AdjustAsync(string customerId, int points, string reason, UserAccount actor,
        string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken cancellationToken = default);
    Task<LoyaltyLedgerEntry> ReverseOrderAsync(string customerId, string orderId, string reason, UserAccount actor,
        string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken cancellationToken = default);
}

public sealed class LoyaltyLedger(IEnumerable<LoyaltyLedgerEntry>? seed = null) : ILoyaltyLedgerStore
{
    private readonly List<LoyaltyLedgerEntry> _entries = seed?.ToList() ?? [];
    public IReadOnlyList<LoyaltyLedgerEntry> Entries => _entries;

    public int AvailablePoints(string customerId) => _entries.Where(entry => entry.CustomerId == customerId).Sum(entry => entry.Points);
    public Task<int> AvailablePointsAsync(string customerId, CancellationToken cancellationToken = default) => Task.FromResult(AvailablePoints(customerId));
    public Task<IReadOnlyList<LoyaltyLedgerEntry>> EntriesAsync(string customerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<LoyaltyLedgerEntry>>(_entries.Where(entry => entry.CustomerId == customerId).OrderBy(entry => entry.CreatedAt).ToList());
    public Task<int> EarnedPointsAsync(string customerId, DateTimeOffset since, CancellationToken cancellationToken = default) =>
        Task.FromResult(_entries.Where(entry => entry.CustomerId == customerId && entry.CreatedAt >= since && entry.Type is LoyaltyLedgerEntryType.Earn or LoyaltyLedgerEntryType.Reverse).Sum(entry => entry.Points));

    public LoyaltyLedgerEntry Earn(string customerId, string orderId, decimal eligibleNetSpend, LoyaltyPolicy policy,
        string actorId, string workSessionId, string idempotencyKey, DateTimeOffset now)
    {
        policy = policy.Validate();
        if (_entries.FirstOrDefault(entry => entry.IdempotencyKey == idempotencyKey) is { } existing) return existing;
        if (eligibleNetSpend < 0m || decimal.Truncate(eligibleNetSpend) != eligibleNetSpend)
            throw new ArgumentOutOfRangeException(nameof(eligibleNetSpend), "Giá trị tích điểm phải là VND nguyên không âm.");
        var points = policy.EarnPoints(eligibleNetSpend, 0);
        var entry = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, LoyaltyLedgerEntryType.Earn,
            points, 0m, idempotencyKey, actorId, workSessionId, "Tích điểm sau thanh toán", now);
        _entries.Add(entry);
        return entry;
    }

    public LoyaltyLedgerEntry ReserveRedemption(string customerId, string orderId, int points, LoyaltyPolicy policy,
        UserAccount actor, string workSessionId, string idempotencyKey, DateTimeOffset now)
    {
        policy = policy.Validate();
        if (_entries.FirstOrDefault(entry => entry.IdempotencyKey == idempotencyKey) is { } existing) return existing;
        if (!actor.Permissions.Contains(PosPermission.LoyaltyRedeem))
            throw new UnauthorizedAccessException("Tài khoản không có quyền dùng điểm.");
        if (points < policy.MinimumRedemptionPoints || points % policy.RedemptionStepPoints != 0)
            throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng không hợp lệ theo chính sách.");
        if (policy.MaximumRedemptionPoints > 0 && points > policy.MaximumRedemptionPoints)
            throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng vượt giới hạn.");
        if (points > AvailablePoints(customerId)) throw new InvalidOperationException("Không đủ điểm khả dụng.");
        var entry = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, LoyaltyLedgerEntryType.Reserve,
            -points, points * policy.RedemptionVndPerPoint, idempotencyKey, actor.Id, workSessionId, "Reserve dùng điểm", now);
        _entries.Add(entry);
        return entry;
    }

    public LoyaltyLedgerEntry CommitRedemption(LoyaltyLedgerEntry reservation, string idempotencyKey, DateTimeOffset now)
    {
        if (_entries.FirstOrDefault(entry => entry.IdempotencyKey == idempotencyKey) is { } existing) return existing;
        if (reservation.Type != LoyaltyLedgerEntryType.Reserve || reservation.Points >= 0)
            throw new InvalidOperationException("Reservation dùng điểm không hợp lệ.");
        var entry = reservation with { Id = Guid.NewGuid().ToString("N"), Type = LoyaltyLedgerEntryType.Redeem, Points = 0, IdempotencyKey = idempotencyKey, Reason = "Commit dùng điểm sau thanh toán", CreatedAt = now };
        _entries.Add(entry);
        return entry;
    }

    public LoyaltyLedgerEntry ReleaseRedemption(LoyaltyLedgerEntry reservation, string idempotencyKey, DateTimeOffset now)
    {
        if (_entries.FirstOrDefault(entry => entry.IdempotencyKey == idempotencyKey) is { } existing) return existing;
        if (reservation.Type != LoyaltyLedgerEntryType.Reserve || reservation.Points >= 0)
            throw new InvalidOperationException("Reservation dùng điểm không hợp lệ.");
        var entry = reservation with { Id = Guid.NewGuid().ToString("N"), Type = LoyaltyLedgerEntryType.Release, Points = -reservation.Points, MonetaryValue = 0m, IdempotencyKey = idempotencyKey, Reason = "Release dùng điểm", CreatedAt = now };
        _entries.Add(entry);
        return entry;
    }

    public Task<LoyaltyLedgerEntry> EarnAsync(string customerId, string orderId, decimal eligibleNetSpend, LoyaltyPolicy policy,
        string actorId, string workSessionId, string idempotencyKey, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult(Earn(customerId, orderId, eligibleNetSpend, policy, actorId, workSessionId, idempotencyKey, now));

    public Task<LoyaltyLedgerEntry> ReserveRedemptionAsync(string customerId, string orderId, int points, LoyaltyPolicy policy,
        UserAccount actor, string workSessionId, string idempotencyKey, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReserveRedemption(customerId, orderId, points, policy, actor, workSessionId, idempotencyKey, now));

    public Task<LoyaltyLedgerEntry> CommitRedemptionAsync(LoyaltyLedgerEntry reservation, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult(CommitRedemption(reservation, idempotencyKey, now));

    public Task<LoyaltyLedgerEntry> ReleaseRedemptionAsync(LoyaltyLedgerEntry reservation, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default) =>
        Task.FromResult(ReleaseRedemption(reservation, idempotencyKey, now));

    public Task<LoyaltyLedgerEntry> AdjustAsync(string customerId, int points, string reason, UserAccount actor,
        string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(AddCorrection(customerId, "", LoyaltyLedgerEntryType.Adjust, points, reason, actor, workSessionId, idempotencyKey, now, allowNegativeBalance));

    public Task<LoyaltyLedgerEntry> ReverseOrderAsync(string customerId, string orderId, string reason, UserAccount actor,
        string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken cancellationToken = default)
    {
        if (_entries.FirstOrDefault(entry => entry.IdempotencyKey == idempotencyKey) is { } existing) return Task.FromResult(existing);
        var originalPoints = _entries.Where(entry => entry.CustomerId == customerId && entry.OrderId == orderId && entry.Type is LoyaltyLedgerEntryType.Earn or LoyaltyLedgerEntryType.Reserve).Sum(entry => entry.Points);
        if (originalPoints == 0) throw new InvalidOperationException("Đơn hàng không có điểm cần đảo.");
        return Task.FromResult(AddCorrection(customerId, orderId, LoyaltyLedgerEntryType.Reverse, -originalPoints, reason, actor, workSessionId, idempotencyKey, now, allowNegativeBalance));
    }

    private LoyaltyLedgerEntry AddCorrection(string customerId, string orderId, LoyaltyLedgerEntryType type, int points, string reason,
        UserAccount actor, string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance)
    {
        if (!actor.Permissions.Contains(PosPermission.PromotionsManage) && !actor.Permissions.Contains(PosPermission.SettingsManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền điều chỉnh điểm.");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Nhập lý do điều chỉnh điểm.");
        if (_entries.FirstOrDefault(entry => entry.IdempotencyKey == idempotencyKey) is { } existing) return existing;
        if (!allowNegativeBalance && AvailablePoints(customerId) + points < 0) throw new InvalidOperationException("Điều chỉnh làm số dư điểm âm.");
        var entry = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, type, points, 0m, idempotencyKey, actor.Id, workSessionId, reason.Trim(), now);
        _entries.Add(entry);
        return entry;
    }
}

public static class DiscountCalculator
{
    public static PriceAdjustment ManualPercentage(Cart cart, decimal percent, string reason, UserAccount actor, UserAccount? approver = null)
    {
        if (!actor.Permissions.Contains(PosPermission.DiscountApply) && approver?.Permissions.Contains(PosPermission.DiscountOverrideLimit) != true)
            throw new UnauthorizedAccessException("Tài khoản không có quyền áp dụng giảm giá.");
        if (percent <= 0m || percent > 100m || percent != decimal.Round(percent, 2))
            throw new ArgumentOutOfRangeException(nameof(percent), "Tỷ lệ giảm phải lớn hơn 0 và không vượt 100%.");
        var amount = RoundVnd(cart.Subtotal * percent / 100m);
        return Build(cart, PriceAdjustmentSource.Manual, PriceAdjustmentKind.Percentage, $"Giảm {percent:0.##}%", percent, amount, reason, actor, approver);
    }

    public static PriceAdjustment ManualFixed(Cart cart, decimal amount, string reason, UserAccount actor, UserAccount? approver = null)
    {
        if (!actor.Permissions.Contains(PosPermission.DiscountApply) && approver?.Permissions.Contains(PosPermission.DiscountOverrideLimit) != true)
            throw new UnauthorizedAccessException("Tài khoản không có quyền áp dụng giảm giá.");
        if (!IsPositiveWholeVnd(amount)) throw new ArgumentOutOfRangeException(nameof(amount), "Số tiền giảm phải là VND nguyên dương.");
        if (amount > cart.Subtotal) throw new InvalidOperationException("Số tiền giảm vượt quá giá trị đủ điều kiện.");
        return Build(cart, PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount, "Giảm tiền", amount, amount, reason, actor, approver);
    }

    public static PriceAdjustment Coupon(Cart cart, Coupon coupon, DateTimeOffset now)
    {
        if (!coupon.IsActive) throw new InvalidOperationException("Coupon chưa được kích hoạt.");
        if (now < coupon.StartsAt || now > coupon.EndsAt) throw new InvalidOperationException("Coupon đã hết hạn hoặc chưa đến thời gian áp dụng.");
        if (coupon.UsageLimit > 0 && coupon.Used >= coupon.UsageLimit) throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
        if (cart.Subtotal < coupon.MinimumSpend) throw new InvalidOperationException("Đơn hàng chưa đạt giá trị tối thiểu của coupon.");
        var amount = coupon.Kind == PriceAdjustmentKind.Percentage ? RoundVnd(cart.Subtotal * coupon.Value / 100m) : coupon.Value;
        amount = Math.Min(amount, cart.NetSubtotal);
        return Build(cart, PriceAdjustmentSource.Coupon, coupon.Kind, coupon.Label, coupon.Value, amount, "Coupon", null, null, coupon.Id, coupon.Version, MaskCoupon(coupon.Code));
    }

    public static PriceAdjustment LoyaltyRedemption(Cart cart, int points, LoyaltyPolicy policy, string customerId, UserAccount actor)
    {
        if (!actor.Permissions.Contains(PosPermission.LoyaltyRedeem)) throw new UnauthorizedAccessException("Tài khoản không có quyền dùng điểm.");
        if (points < policy.MinimumRedemptionPoints || (points % policy.RedemptionStepPoints) != 0)
            throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng không hợp lệ theo chính sách.");
        if (policy.MaximumRedemptionPoints > 0 && points > policy.MaximumRedemptionPoints)
            throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng vượt giới hạn.");
        var amount = Math.Min(points * policy.RedemptionVndPerPoint, cart.NetSubtotal);
        return Build(cart, PriceAdjustmentSource.Loyalty, PriceAdjustmentKind.Points, "Dùng điểm", points, amount, customerId, actor);
    }

    internal static PriceAdjustment Build(Cart cart, PriceAdjustmentSource source, PriceAdjustmentKind kind, string label,
        decimal requested, decimal amount, string reason, UserAccount? actor, UserAccount? approver = null,
        string? ruleId = null, int ruleVersion = 0, string? maskedCode = null)
    {
        if (cart.IsEmpty) throw new InvalidOperationException("Giỏ hàng trống.");
        if (amount <= 0m || amount > cart.NetSubtotal) throw new InvalidOperationException("Giảm giá không hợp lệ với tổng hiện tại.");
        var id = Guid.NewGuid().ToString("N");
        return new PriceAdjustment(id, source, kind, label, requested, amount, reason,
            actor?.Id, actor?.DisplayName ?? "", approver?.Id, approver?.DisplayName ?? "", ruleId, ruleVersion, maskedCode,
            Allocate(cart.Lines, id, amount));
    }

    public static IReadOnlyList<AdjustmentAllocation> Allocate(IReadOnlyList<CartLine> lines, string adjustmentId, decimal amount)
    {
        var gross = lines.Sum(line => line.LineTotal);
        if (amount < 0m || amount > gross) throw new InvalidOperationException("Không thể phân bổ giảm giá vượt tổng dòng hàng.");
        var ordered = lines.Select((line, index) => new { Line = line, Index = index, Id = StableLineId(line, index) }).ToList();
        var floors = ordered.Select(item => new
        {
            item.Id,
            Raw = gross == 0m ? 0m : amount * item.Line.LineTotal / gross,
            Max = item.Line.LineTotal
        }).Select(item => new { item.Id, Floor = Math.Min(decimal.Floor(item.Raw), item.Max), Remainder = item.Raw - decimal.Floor(item.Raw) }).ToList();
        var remaining = (int)(amount - floors.Sum(x => x.Floor));
        var bonuses = floors.OrderByDescending(x => x.Remainder).ThenBy(x => x.Id, StringComparer.Ordinal).Take(remaining).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        return floors.Select(x => new AdjustmentAllocation(adjustmentId, x.Id, x.Floor + (bonuses.Contains(x.Id) ? 1m : 0m), x.Floor + (bonuses.Contains(x.Id) ? 1m : 0m))).ToList();
    }

    private static string StableLineId(CartLine line, int index) => $"{index:D4}:{line.Product.Id}:{line.UnitPrice:0.##}:{line.Quantity}";
    internal static decimal RoundVnd(decimal value) => decimal.Round(value, 0, MidpointRounding.AwayFromZero);
    private static bool IsPositiveWholeVnd(decimal value) => value > 0m && decimal.Truncate(value) == value;
    private static string MaskCoupon(string code)
    {
        var normalized = Pos.Core.Coupon.NormalizeCode(code);
        return normalized.Length <= 4 ? "****" : $"{normalized[..2]}***{normalized[^2..]}";
    }
}
