using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("customers")]
internal sealed class CustomerRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string NormalizedPhone { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string TierName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Birthday { get; set; } = "";
    public string Note { get; set; } = "";
    [Indexed] public int Status { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("coupons")]
internal sealed class CouponRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Code { get; set; } = "";
    [Indexed(Unique = true)] public string NormalizedCode { get; set; } = "";
    public string Label { get; set; } = "";
    public int Kind { get; set; }
    public decimal Value { get; set; }
    public string StartsAt { get; set; } = "";
    public string EndsAt { get; set; } = "";
    [Indexed] public bool IsActive { get; set; }
    public decimal MinimumSpend { get; set; }
    public int UsageLimit { get; set; }
    public int Used { get; set; }
    public bool Combinable { get; set; }
    public int Version { get; set; }
}

[Table("coupon_reservations")]
internal sealed class CouponReservationRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string CouponId { get; set; } = "";
    public int CouponVersion { get; set; }
    [Indexed] public string NormalizedCode { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    public string PaymentSessionId { get; set; } = "";
    public string? CustomerId { get; set; }
    public string CashierId { get; set; } = "";
    public string WorkSessionId { get; set; } = "";
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    public string ReservedAt { get; set; } = "";
    public string ExpiresAt { get; set; } = "";
    [Indexed] public int Status { get; set; }
}

[Table("coupon_consumptions")]
internal sealed class CouponConsumptionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string CouponId { get; set; } = "";
    public int CouponVersion { get; set; }
    [Indexed] public string OrderCode { get; set; } = "";
    [Indexed] public string ReservationId { get; set; } = "";
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    public string ConsumedAt { get; set; } = "";
}

[Table("coupon_reversals")]
internal sealed class CouponReversalRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string ConsumptionId { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    public string FinancialCorrectionId { get; set; } = "";
    public string Reason { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}

[Table("promotion_rules")]
internal sealed class PromotionRuleRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public int Kind { get; set; }
    public decimal Value { get; set; }
    public string StartsAt { get; set; } = "";
    public string EndsAt { get; set; } = "";
    [Indexed] public bool IsActive { get; set; }
    public decimal MinimumSpend { get; set; }
    public string StackingGroup { get; set; } = "default";
    public bool Combinable { get; set; }
    public int Priority { get; set; }
    public int Version { get; set; }
}

[Table("discount_audit_events")]
internal sealed class DiscountAuditEventRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Action { get; set; } = "";
    [Indexed] public string QuoteKey { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ActorRoleId { get; set; } = "";
    public string WorkSessionId { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public string Reason { get; set; } = "";
    [Indexed] public string? OrderCode { get; set; }
    public string? ApproverId { get; set; }
    public int? Source { get; set; }
    public string? RuleId { get; set; }
    public int RuleVersion { get; set; }
    public decimal BeforeAmount { get; set; }
    public decimal AfterAmount { get; set; }
    public string SafeReference { get; set; } = "";
}

[Table("loyalty_ledger_entries")]
internal sealed class LoyaltyLedgerEntryRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string CustomerId { get; set; } = "";
    [Indexed] public string OrderId { get; set; } = "";
    public int Type { get; set; }
    [Indexed(Unique = true)] public string? ReservationId { get; set; }
    public int Points { get; set; }
    public decimal MonetaryValue { get; set; }
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string WorkSessionId { get; set; } = "";
    public string Reason { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}

internal sealed class CustomerTierRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Name { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

public sealed class SqliteCustomerTierStore(string databasePath) : ICustomerTierStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<CustomerTier>> AllAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<CustomerTierRow>().OrderBy(row => row.Name).ToListAsync();
        return rows.Select(row => new CustomerTier(row.Id, row.Name)).ToList();
    }

    public async Task SaveAsync(CustomerTier tier, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var id = string.IsNullOrWhiteSpace(tier.Id) ? Guid.NewGuid().ToString("N") : tier.Id.Trim();
        var name = (tier.Name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Nhập tên hạng thành viên.");
        var now = DateTimeOffset.Now.ToString("O");
        await _db.RunInTransactionAsync(connection =>
        {
            var duplicate = connection.Table<CustomerTierRow>().FirstOrDefault(row => row.Id != id && row.Name.ToLower() == name.ToLower());
            if (duplicate is not null) throw new InvalidOperationException("Hạng thành viên đã tồn tại.");
            var existing = connection.Find<CustomerTierRow>(id);
            connection.InsertOrReplace(new CustomerTierRow { Id = id, Name = name, CreatedAt = existing?.CreatedAt ?? now, UpdatedAt = now });
        });
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<CustomerTierRow>(id);
            if (row is null) return;
            var inUse = connection.Table<CustomerRow>().Any(customer => customer.TierName == row.Name);
            if (inUse) throw new InvalidOperationException("Không thể xóa hạng đang được gán cho khách hàng.");
            connection.Delete(row);
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<CustomerTierRow>();
        var defaults = new[] { new CustomerTier("member", "Thành viên"), new CustomerTier("silver", "Bạc"), new CustomerTier("gold", "Vàng"), new CustomerTier("diamond", "Kim cương") };
        var now = DateTimeOffset.Now.ToString("O");
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var tier in defaults)
            {
                if (connection.Find<CustomerTierRow>(tier.Id) is null && !connection.Table<CustomerTierRow>().Any(row => row.Name == tier.Name))
                    connection.Insert(new CustomerTierRow { Id = tier.Id, Name = tier.Name, CreatedAt = now, UpdatedAt = now });
            }
        });
        _ready = true;
    }
}

public sealed class SqliteCustomerStore(string databasePath) : ICustomerStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<Customer>> AllAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<CustomerRow>().OrderBy(row => row.DisplayName).ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    public async Task<Customer?> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<CustomerRow>(id);
        return row is null ? null : FromRow(row);
    }

    public async Task SaveAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var normalized = CustomerPrivacy.NormalizePhone(customer.NormalizedPhone);
        if (normalized.Length < 3) throw new InvalidOperationException("Số điện thoại khách hàng không hợp lệ.");
        var now = DateTimeOffset.Now;
        var stored = customer with
        {
            Id = string.IsNullOrWhiteSpace(customer.Id) ? Guid.NewGuid().ToString("N") : customer.Id,
            NormalizedPhone = normalized,
            CreatedAt = customer.CreatedAt == default ? now : customer.CreatedAt,
            UpdatedAt = now,
        };
        await _db.RunInTransactionAsync(connection =>
        {
            var existing = connection.Table<CustomerRow>().FirstOrDefault(row => row.NormalizedPhone == normalized && row.Id != stored.Id);
            if (existing is not null) throw new InvalidOperationException("Số điện thoại thành viên đã tồn tại.");
            connection.InsertOrReplace(ToRow(stored));
        });
    }

    public async Task<IReadOnlyList<Customer>> SearchAsync(string normalizedPhoneOrNameFragment, int limit = 5, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var query = normalizedPhoneOrNameFragment.Trim();
        if (query.Length < 2) throw new InvalidOperationException("Vui lòng nhập ít nhất 2 ký tự hoặc 3 chữ số để tìm khách hàng.");
        var normalizedPhone = CustomerPrivacy.NormalizePhone(query);
        var cappedLimit = Math.Clamp(limit, 1, 20);
        var rows = await _db.Table<CustomerRow>()
            .Where(row => row.Status == (int)CustomerStatus.Active)
            .OrderBy(row => row.DisplayName)
            .ToListAsync();
        return rows
            .Where(row => (normalizedPhone.Length >= 3 && row.NormalizedPhone.Contains(normalizedPhone, StringComparison.Ordinal))
                || row.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase))
            .Take(cappedLimit)
            .Select(FromRow)
            .ToList();
    }

    public async Task<IReadOnlyList<Customer>> SearchByPhoneAsync(string normalizedFragment, int limit = 5, CancellationToken cancellationToken = default)
    {
        if (normalizedFragment.Length < 3) throw new InvalidOperationException("Vui lòng nhập ít nhất 3 chữ số để tìm khách hàng.");
        return await SearchAsync(normalizedFragment, limit, cancellationToken);
    }

    public async Task ArchiveAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<CustomerRow>(id);
        if (row is null) return;
        row.Status = (int)CustomerStatus.Inactive;
        row.UpdatedAt = DateTimeOffset.Now.ToString("O");
        await _db.UpdateAsync(row);
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<CustomerRow>();
        await EnsureColumnAsync("Email", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("Birthday", "TEXT NOT NULL DEFAULT ''");
        await EnsureColumnAsync("Note", "TEXT NOT NULL DEFAULT ''");
        _ready = true;
    }

    private static CustomerRow ToRow(Customer customer) => new()
    {
        Id = customer.Id,
        NormalizedPhone = customer.NormalizedPhone,
        DisplayName = customer.DisplayName,
        TierName = customer.TierName,
        Email = customer.Email,
        Birthday = customer.Birthday?.ToString("yyyy-MM-dd") ?? "",
        Note = customer.Note,
        Status = (int)customer.Status,
        CreatedAt = customer.CreatedAt.ToString("O"),
        UpdatedAt = customer.UpdatedAt.ToString("O"),
    };

    private async Task EnsureColumnAsync(string column, string definition)
    {
        try { await _db.ExecuteAsync($"ALTER TABLE customers ADD COLUMN {column} {definition}"); }
        catch { }
    }

    private static Customer FromRow(CustomerRow row) => new(
        row.Id, row.NormalizedPhone, row.DisplayName, row.TierName,
        (CustomerStatus)row.Status, DateTimeOffset.Parse(row.CreatedAt), DateTimeOffset.Parse(row.UpdatedAt),
        row.Email ?? "", DateOnly.TryParse(row.Birthday, out var birthday) ? birthday : null, row.Note ?? "");
}

public sealed class SqliteCouponStore(string databasePath) : ICouponStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<Coupon>> AllAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<CouponRow>().OrderBy(row => row.Label).ToListAsync();
        var reversals = (await _db.Table<CouponReversalRow>().ToListAsync()).Select(row => row.ConsumptionId).ToHashSet(StringComparer.Ordinal);
        var consumptions = await _db.Table<CouponConsumptionRow>().ToListAsync();
        return rows.Select(FromRow).Select(coupon => coupon with
        {
            Used = consumptions.Count(row => row.CouponId == coupon.Id && !reversals.Contains(row.Id))
        }).ToList();
    }

    public async Task SaveAsync(Coupon coupon, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        if (string.IsNullOrWhiteSpace(coupon.NormalizedCode) || coupon.NormalizedCode.Length < 3)
            throw new InvalidOperationException("Mã coupon phải có ít nhất 3 ký tự.");
        await _db.RunInTransactionAsync(connection =>
        {
            if (connection.Table<CouponRow>().Any(row => row.NormalizedCode == coupon.NormalizedCode && row.Id != coupon.Id))
                throw new InvalidOperationException("Mã coupon đã tồn tại.");
            connection.InsertOrReplace(ToRow(coupon));
        });
    }

    public async Task<Coupon?> FindActiveByCodeAsync(string normalizedCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.Table<CouponRow>()
            .Where(item => item.IsActive && item.NormalizedCode == normalizedCode)
            .FirstOrDefaultAsync();
        return row is null ? null : FromRow(row);
    }

    public async Task<CouponReservation> ReserveAsync(Coupon coupon, string orderCode, string paymentSessionId, string? customerId,
        string cashierId, string workSessionId, string idempotencyKey, DateTimeOffset now, TimeSpan ttl,
        CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        CouponReservation? reservation = null;
        await _db.RunInTransactionAsync(connection =>
        {
            reservation = connection.Table<CouponReservationRow>().ToList()
                .Where(row => row.CouponId == coupon.Id && row.CouponVersion == coupon.Version && row.OrderCode == orderCode
                    && row.PaymentSessionId == paymentSessionId && row.Status == (int)CouponReservationStatus.Reserved
                    && DateTimeOffset.Parse(row.ExpiresAt) > now)
                .OrderByDescending(row => row.ReservedAt).FirstOrDefault()?.Let(FromRow);
            if (reservation is not null) return;
            var sameRequest = connection.Table<CouponReservationRow>().FirstOrDefault(row => row.IdempotencyKey == idempotencyKey);
            if (sameRequest is not null && sameRequest.Status == (int)CouponReservationStatus.Reserved && DateTimeOffset.Parse(sameRequest.ExpiresAt) > now)
            { reservation = FromRow(sameRequest); return; }
            if (sameRequest is not null) idempotencyKey += $":retry:{Guid.NewGuid():N}";
            var storedCoupon = connection.Find<CouponRow>(coupon.Id)?.Let(FromRow)
                ?? throw new InvalidOperationException("Không tìm thấy coupon hợp lệ.");
            if (!storedCoupon.IsActive || now < storedCoupon.StartsAt || now > storedCoupon.EndsAt) throw new InvalidOperationException("Coupon không còn hiệu lực.");
            var reversedConsumptionIds = connection.Table<CouponReversalRow>().ToList().Select(x => x.ConsumptionId).ToHashSet();
            var consumed = connection.Table<CouponConsumptionRow>().Where(row => row.CouponId == storedCoupon.Id).ToList().Count(x => !reversedConsumptionIds.Contains(x.Id));
            var activeReservations = connection.Table<CouponReservationRow>()
                .Where(row => row.CouponId == storedCoupon.Id && row.Status == (int)CouponReservationStatus.Reserved)
                .ToList()
                .Count(row => DateTimeOffset.Parse(row.ExpiresAt) > now);
            if (storedCoupon.UsageLimit > 0 && consumed + activeReservations >= storedCoupon.UsageLimit)
                throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
            reservation = new CouponReservation(Guid.NewGuid().ToString("N"), storedCoupon.Id, storedCoupon.Version, storedCoupon.NormalizedCode,
                orderCode, paymentSessionId, customerId, cashierId, workSessionId, idempotencyKey, now, now.Add(ttl));
            connection.Insert(ToRow(reservation));
        });
        return reservation!;
    }

    public async Task<CouponConsumption> ConsumeAsync(string reservationId, string orderCode, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        CouponConsumption? consumption = null;
        await _db.RunInTransactionAsync(connection =>
        {
            consumption = connection.Table<CouponConsumptionRow>().FirstOrDefault(row => row.IdempotencyKey == idempotencyKey)?.Let(FromRow);
            if (consumption is not null) return;
            var reservationRow = connection.Find<CouponReservationRow>(reservationId)
                ?? throw new InvalidOperationException("Không tìm thấy reservation coupon.");
            var reservation = FromRow(reservationRow);
            if (reservation.OrderCode != orderCode) throw new InvalidOperationException("Reservation coupon không khớp đơn hàng.");
            if (reservation.Status != CouponReservationStatus.Reserved) throw new InvalidOperationException("Reservation coupon không còn khả dụng.");
            if (reservation.ExpiresAt <= now) throw new InvalidOperationException("Reservation coupon đã hết hạn.");
            if (connection.Table<CouponConsumptionRow>().Any(row => row.CouponId == reservation.CouponId && row.OrderCode == orderCode))
                throw new InvalidOperationException("Coupon đã được consume cho đơn hàng này.");
            var coupon = connection.Find<CouponRow>(reservation.CouponId)
                ?? throw new InvalidOperationException("Không tìm thấy coupon.");
            var reversedConsumptionIds = connection.Table<CouponReversalRow>().ToList().Select(x => x.ConsumptionId).ToHashSet();
            var consumed = connection.Table<CouponConsumptionRow>().Where(row => row.CouponId == reservation.CouponId).ToList().Count(x => !reversedConsumptionIds.Contains(x.Id));
            if (coupon.UsageLimit > 0 && consumed >= coupon.UsageLimit)
                throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
            consumption = new CouponConsumption(Guid.NewGuid().ToString("N"), reservation.CouponId, reservation.CouponVersion,
                orderCode, reservation.Id, idempotencyKey, now);
            connection.Insert(ToRow(consumption));
            reservationRow.Status = (int)CouponReservationStatus.Consumed;
            connection.Update(reservationRow);
        });
        return consumption!;
    }

    public async Task<CouponReservation> ReleaseAsync(string reservationId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        CouponReservation? released = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<CouponReservationRow>(reservationId)
                ?? throw new InvalidOperationException("Không tìm thấy reservation coupon.");
            var reservation = FromRow(row);
            if (reservation.Status != CouponReservationStatus.Reserved)
            {
                released = reservation;
                return;
            }
            row.Status = (int)(reservation.ExpiresAt <= now ? CouponReservationStatus.Expired : CouponReservationStatus.Released);
            connection.Update(row);
            released = FromRow(row);
        });
        return released!;
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<CouponRow>();
        await _db.CreateTableAsync<CouponReservationRow>();
        await _db.CreateTableAsync<CouponConsumptionRow>();
        await _db.CreateTableAsync<CouponReversalRow>();
        _ready = true;
    }

    private static CouponRow ToRow(Coupon coupon) => new()
    {
        Id = coupon.Id,
        Code = coupon.Code,
        NormalizedCode = coupon.NormalizedCode,
        Label = coupon.Label,
        Kind = (int)coupon.Kind,
        Value = coupon.Value,
        StartsAt = coupon.StartsAt.ToString("O"),
        EndsAt = coupon.EndsAt.ToString("O"),
        IsActive = coupon.IsActive,
        MinimumSpend = coupon.MinimumSpend,
        UsageLimit = coupon.UsageLimit,
        Used = coupon.Used,
        Combinable = coupon.Combinable,
        Version = coupon.Version,
    };

    private static Coupon FromRow(CouponRow row) => new(row.Id, row.Code, row.Label, (PriceAdjustmentKind)row.Kind, row.Value,
        DateTimeOffset.Parse(row.StartsAt), DateTimeOffset.Parse(row.EndsAt), row.IsActive, row.MinimumSpend,
        row.UsageLimit, row.Used, row.Combinable, row.Version);

    private static CouponReservationRow ToRow(CouponReservation reservation) => new()
    {
        Id = reservation.Id,
        CouponId = reservation.CouponId,
        CouponVersion = reservation.CouponVersion,
        NormalizedCode = reservation.NormalizedCode,
        OrderCode = reservation.OrderCode,
        PaymentSessionId = reservation.PaymentSessionId,
        CustomerId = reservation.CustomerId,
        CashierId = reservation.CashierId,
        WorkSessionId = reservation.WorkSessionId,
        IdempotencyKey = reservation.IdempotencyKey,
        ReservedAt = reservation.ReservedAt.ToString("O"),
        ExpiresAt = reservation.ExpiresAt.ToString("O"),
        Status = (int)reservation.Status,
    };

    private static CouponReservation FromRow(CouponReservationRow row) => new(row.Id, row.CouponId, row.CouponVersion,
        row.NormalizedCode, row.OrderCode, row.PaymentSessionId, row.CustomerId, row.CashierId, row.WorkSessionId,
        row.IdempotencyKey, DateTimeOffset.Parse(row.ReservedAt), DateTimeOffset.Parse(row.ExpiresAt),
        (CouponReservationStatus)row.Status);

    private static CouponConsumptionRow ToRow(CouponConsumption consumption) => new()
    {
        Id = consumption.Id,
        CouponId = consumption.CouponId,
        CouponVersion = consumption.CouponVersion,
        OrderCode = consumption.OrderCode,
        ReservationId = consumption.ReservationId,
        IdempotencyKey = consumption.IdempotencyKey,
        ConsumedAt = consumption.ConsumedAt.ToString("O"),
    };

    private static CouponConsumption FromRow(CouponConsumptionRow row) => new(row.Id, row.CouponId, row.CouponVersion,
        row.OrderCode, row.ReservationId, row.IdempotencyKey, DateTimeOffset.Parse(row.ConsumedAt));
}

public sealed class SqliteDiscountAuditStore(string databasePath) : IDiscountAuditStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task AppendAsync(DiscountAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            if (connection.Find<DiscountAuditEventRow>(auditEvent.Id) is null) connection.Insert(ToRow(auditEvent));
        });
    }

    public async Task<IReadOnlyList<DiscountAuditEvent>> ByQuoteAsync(string quoteKey, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<DiscountAuditEventRow>().Where(row => row.QuoteKey == quoteKey).OrderBy(row => row.Timestamp).ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    public async Task<IReadOnlyList<DiscountAuditEvent>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<DiscountAuditEventRow>().Where(row => row.OrderCode == orderCode).OrderBy(row => row.Timestamp).ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<DiscountAuditEventRow>();
        _ready = true;
    }

    private static DiscountAuditEventRow ToRow(DiscountAuditEvent auditEvent) => new()
    {
        Id = auditEvent.Id,
        Action = auditEvent.Action,
        QuoteKey = auditEvent.QuoteKey,
        ActorId = auditEvent.ActorId,
        ActorRoleId = auditEvent.ActorRoleId,
        WorkSessionId = auditEvent.WorkSessionId,
        Timestamp = auditEvent.Timestamp.ToString("O"),
        Reason = auditEvent.Reason,
        OrderCode = auditEvent.OrderCode,
        ApproverId = auditEvent.ApproverId,
        Source = auditEvent.Source.HasValue ? (int)auditEvent.Source.Value : null,
        RuleId = auditEvent.RuleId,
        RuleVersion = auditEvent.RuleVersion,
        BeforeAmount = auditEvent.BeforeAmount,
        AfterAmount = auditEvent.AfterAmount,
        SafeReference = auditEvent.SafeReference,
    };

    private static DiscountAuditEvent FromRow(DiscountAuditEventRow row) => new(row.Id, row.Action, row.QuoteKey,
        row.ActorId, row.ActorRoleId, row.WorkSessionId, DateTimeOffset.Parse(row.Timestamp), row.Reason, row.OrderCode,
        row.ApproverId, row.Source.HasValue ? (PriceAdjustmentSource)row.Source.Value : null, row.RuleId,
        row.RuleVersion, row.BeforeAmount, row.AfterAmount, row.SafeReference);
}

public sealed class SqlitePromotionStore(string databasePath) : IPromotionStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task SaveAsync(PromotionRule rule, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(rule));
    }

    public async Task<IReadOnlyList<PromotionRule>> AllAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<PromotionRuleRow>().ToListAsync();
        return rows.Select(FromRow)
            .OrderByDescending(rule => rule.IsActive)
            .ThenByDescending(rule => rule.Priority)
            .ThenBy(rule => rule.Label, StringComparer.CurrentCulture)
            .ToList();
    }

    public async Task<IReadOnlyList<PromotionRule>> ActiveAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<PromotionRuleRow>().Where(row => row.IsActive).ToListAsync();
        return rows
            .Select(FromRow)
            .Where(rule => now >= rule.StartsAt && now <= rule.EndsAt)
            .OrderByDescending(rule => rule.Priority)
            .ThenBy(rule => rule.Label, StringComparer.CurrentCulture)
            .ToList();
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<PromotionRuleRow>();
        _ready = true;
    }

    private static PromotionRuleRow ToRow(PromotionRule rule) => new()
    {
        Id = rule.Id,
        Label = rule.Label,
        Kind = (int)rule.Kind,
        Value = rule.Value,
        StartsAt = rule.StartsAt.ToString("O"),
        EndsAt = rule.EndsAt.ToString("O"),
        IsActive = rule.IsActive,
        MinimumSpend = rule.MinimumSpend,
        StackingGroup = rule.StackingGroup,
        Combinable = rule.Combinable,
        Priority = rule.Priority,
        Version = rule.Version,
    };

    private static PromotionRule FromRow(PromotionRuleRow row) => new(row.Id, row.Label, (PriceAdjustmentKind)row.Kind,
        row.Value, DateTimeOffset.Parse(row.StartsAt), DateTimeOffset.Parse(row.EndsAt), row.IsActive,
        row.MinimumSpend, row.StackingGroup, row.Combinable, row.Priority, row.Version);
}

public sealed class SqliteLoyaltyLedger(string databasePath) : ILoyaltyLedgerStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<LoyaltyLedgerEntry>> EntriesAsync(string customerId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<LoyaltyLedgerEntryRow>()
            .Where(row => row.CustomerId == customerId)
            .OrderBy(row => row.CreatedAt)
            .ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    public async Task<int> AvailablePointsAsync(string customerId, CancellationToken cancellationToken = default)
    {
        var entries = await EntriesAsync(customerId, cancellationToken);
        return entries.Sum(entry => entry.Points);
    }

    public async Task<int> TotalAvailablePointsAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<LoyaltyLedgerEntryRow>().ToListAsync();
        return rows.Sum(row => row.Points);
    }

    public async Task<int> EarnedPointsAsync(string customerId, DateTimeOffset since, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<LoyaltyLedgerEntryRow>().Where(row => row.CustomerId == customerId).ToListAsync();
        return rows.Where(row => DateTimeOffset.Parse(row.CreatedAt) >= since && row.Type is (int)LoyaltyLedgerEntryType.Earn or (int)LoyaltyLedgerEntryType.Reverse).Sum(row => row.Points);
    }

    public async Task<LoyaltyLedgerEntry> AddEntryAsync(LoyaltyLedgerEntry entry, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        LoyaltyLedgerEntry? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            saved = connection.Table<LoyaltyLedgerEntryRow>().FirstOrDefault(row => row.IdempotencyKey == entry.IdempotencyKey)?.Let(FromRow);
            if (saved is not null) return;
            connection.Insert(ToRow(entry));
            saved = entry;
        });
        return saved!;
    }

    public async Task<LoyaltyLedgerEntry> EarnAsync(string customerId, string orderId, decimal eligibleNetSpend, LoyaltyPolicy policy,
        string actorId, string workSessionId, string idempotencyKey, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        policy = policy.Validate();
        if (eligibleNetSpend < 0m || decimal.Truncate(eligibleNetSpend) != eligibleNetSpend)
            throw new ArgumentOutOfRangeException(nameof(eligibleNetSpend), "Giá trị tích điểm phải là VND nguyên không âm.");
        var points = policy.EarnPoints(eligibleNetSpend, 0);
        var entry = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, LoyaltyLedgerEntryType.Earn,
            points, 0m, idempotencyKey, actorId, workSessionId, "Tích điểm sau thanh toán", now);
        return await AddEntryAsync(entry, cancellationToken);
    }

    public async Task<LoyaltyLedgerEntry> ReserveRedemptionAsync(string customerId, string orderId, int points, LoyaltyPolicy policy,
        UserAccount actor, string workSessionId, string idempotencyKey, DateTimeOffset now, UserAccount? approver = null, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        LoyaltyLedgerEntry? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            policy = policy.Validate();
            saved = connection.Table<LoyaltyLedgerEntryRow>().FirstOrDefault(row => row.IdempotencyKey == idempotencyKey)?.Let(FromRow);
            if (saved is not null) return;
            if (!actor.Permissions.Contains(PosPermission.LoyaltyRedeem))
                throw new UnauthorizedAccessException("Tài khoản không có quyền dùng điểm.");
            if (points < policy.MinimumRedemptionPoints || points % policy.RedemptionStepPoints != 0)
                throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng không hợp lệ theo chính sách.");
            if (policy.MaximumRedemptionPoints > 0 && points > policy.MaximumRedemptionPoints
                && (approver?.Id == actor.Id || approver?.Permissions.Contains(PosPermission.DiscountOverrideLimit) != true))
                throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng vượt giới hạn và cần quản lý khác duyệt.");
            var balance = connection.Table<LoyaltyLedgerEntryRow>().Where(row => row.CustomerId == customerId).ToList().Sum(row => row.Points);
            if (points > balance) throw new InvalidOperationException("Không đủ điểm khả dụng.");
            saved = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, LoyaltyLedgerEntryType.Reserve,
                -points, points * policy.RedemptionVndPerPoint, idempotencyKey, actor.Id, workSessionId, "Reserve dùng điểm", now);
            connection.Insert(ToRow(saved));
        });
        return saved!;
    }

    public async Task<LoyaltyLedgerEntry> CommitRedemptionAsync(LoyaltyLedgerEntry reservation, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (reservation.Type != LoyaltyLedgerEntryType.Reserve || reservation.Points >= 0)
            throw new InvalidOperationException("Reservation dùng điểm không hợp lệ.");
        var entry = reservation with { Id = Guid.NewGuid().ToString("N"), Type = LoyaltyLedgerEntryType.Redeem, Points = 0, IdempotencyKey = idempotencyKey, Reason = "Commit dùng điểm sau thanh toán", CreatedAt = now };
        return await CompleteReservationAsync(reservation, entry, cancellationToken);
    }

    public async Task<LoyaltyLedgerEntry> ReleaseRedemptionAsync(LoyaltyLedgerEntry reservation, string idempotencyKey,
        DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (reservation.Type != LoyaltyLedgerEntryType.Reserve || reservation.Points >= 0)
            throw new InvalidOperationException("Reservation dùng điểm không hợp lệ.");
        var entry = reservation with { Id = Guid.NewGuid().ToString("N"), Type = LoyaltyLedgerEntryType.Release, Points = -reservation.Points, MonetaryValue = 0m, IdempotencyKey = idempotencyKey, Reason = "Release dùng điểm", CreatedAt = now };
        return await CompleteReservationAsync(reservation, entry, cancellationToken);
    }

    public Task<LoyaltyLedgerEntry> AdjustAsync(string customerId, int points, string reason, UserAccount actor,
        string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken cancellationToken = default) =>
        AddCorrectionAsync(customerId, "", LoyaltyLedgerEntryType.Adjust, points, reason, actor, workSessionId, idempotencyKey, now, allowNegativeBalance, cancellationToken);

    public async Task<LoyaltyLedgerEntry> ReverseOrderAsync(string customerId, string orderId, string reason, UserAccount actor,
        string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken cancellationToken = default)
    {
        if (!actor.Permissions.Contains(PosPermission.PromotionsManage) && !actor.Permissions.Contains(PosPermission.SettingsManage))
            throw new UnauthorizedAccessException("Tài khoản không có quyền điều chỉnh điểm.");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Nhập lý do điều chỉnh điểm.");
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        LoyaltyLedgerEntry? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var prefix = idempotencyKey + ":";
            var customerRows = connection.Table<LoyaltyLedgerEntryRow>().Where(row => row.CustomerId == customerId).ToList();
            saved = customerRows.FirstOrDefault(row => row.IdempotencyKey.StartsWith(prefix, StringComparison.Ordinal))?.Let(FromRow);
            if (saved is not null) return;
            var originals = customerRows.Where(row => row.OrderId == orderId
                && (row.Type == (int)LoyaltyLedgerEntryType.Earn || row.Type == (int)LoyaltyLedgerEntryType.Reserve) && row.Points != 0).ToList();
            if (originals.Count == 0) throw new InvalidOperationException("Đơn hàng không có điểm cần đảo.");
            var net = -originals.Sum(row => row.Points);
            if (!allowNegativeBalance && customerRows.Sum(row => row.Points) + net < 0)
                throw new InvalidOperationException("Điều chỉnh làm số dư điểm âm.");
            foreach (var original in originals)
            {
                var reversal = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, LoyaltyLedgerEntryType.Reverse,
                    -original.Points, original.MonetaryValue, prefix + original.Id, actor.Id, workSessionId, reason.Trim(), now);
                connection.Insert(ToRow(reversal));
                saved ??= reversal;
            }
        });
        return saved!;
    }

    private async Task<LoyaltyLedgerEntry> AddCorrectionAsync(string customerId, string orderId, LoyaltyLedgerEntryType type, int points, string reason,
        UserAccount actor, string workSessionId, string idempotencyKey, DateTimeOffset now, bool allowNegativeBalance, CancellationToken cancellationToken)
    {
        if (!actor.Permissions.Contains(PosPermission.PromotionsManage) && !actor.Permissions.Contains(PosPermission.SettingsManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền điều chỉnh điểm.");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Nhập lý do điều chỉnh điểm.");
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        LoyaltyLedgerEntry? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            saved = connection.Table<LoyaltyLedgerEntryRow>().FirstOrDefault(row => row.IdempotencyKey == idempotencyKey)?.Let(FromRow);
            if (saved is not null) return;
            var balance = connection.Table<LoyaltyLedgerEntryRow>().Where(row => row.CustomerId == customerId).ToList().Sum(row => row.Points);
            if (!allowNegativeBalance && balance + points < 0) throw new InvalidOperationException("Điều chỉnh làm số dư điểm âm.");
            saved = new LoyaltyLedgerEntry(Guid.NewGuid().ToString("N"), customerId, orderId, type, points, 0m, idempotencyKey, actor.Id, workSessionId, reason.Trim(), now);
            connection.Insert(ToRow(saved));
        });
        return saved!;
    }

    private async Task<LoyaltyLedgerEntry> CompleteReservationAsync(LoyaltyLedgerEntry reservation,
        LoyaltyLedgerEntry entry, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await ReadyAsync();
        LoyaltyLedgerEntry? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var stored = connection.Find<LoyaltyLedgerEntryRow>(reservation.Id);
            if (stored is null || FromRow(stored) != reservation)
                throw new InvalidOperationException("Reservation dùng điểm không tồn tại hoặc không khớp.");
            var completed = connection.Table<LoyaltyLedgerEntryRow>().FirstOrDefault(row => row.ReservationId == reservation.Id);
            if (completed is not null)
            {
                if (completed.Type != (int)entry.Type)
                    throw new InvalidOperationException("Reservation dùng điểm đã hoàn tất.");
                result = FromRow(completed);
                return;
            }
            var row = ToRow(entry);
            row.ReservationId = reservation.Id;
            connection.Insert(row);
            result = entry;
        });
        return result!;
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<LoyaltyLedgerEntryRow>();
        _ready = true;
    }

    private static LoyaltyLedgerEntryRow ToRow(LoyaltyLedgerEntry entry) => new()
    {
        Id = entry.Id,
        CustomerId = entry.CustomerId,
        OrderId = entry.OrderId,
        Type = (int)entry.Type,
        Points = entry.Points,
        MonetaryValue = entry.MonetaryValue,
        IdempotencyKey = entry.IdempotencyKey,
        ActorId = entry.ActorId,
        WorkSessionId = entry.WorkSessionId,
        Reason = entry.Reason,
        CreatedAt = entry.CreatedAt.ToString("O"),
    };

    private static LoyaltyLedgerEntry FromRow(LoyaltyLedgerEntryRow row) => new(row.Id, row.CustomerId, row.OrderId,
        (LoyaltyLedgerEntryType)row.Type, row.Points, row.MonetaryValue, row.IdempotencyKey, row.ActorId,
        row.WorkSessionId, row.Reason, DateTimeOffset.Parse(row.CreatedAt));
}

internal static class SqliteDiscountMapping
{
    public static TResult Let<T, TResult>(this T value, Func<T, TResult> selector) => selector(value);
}
