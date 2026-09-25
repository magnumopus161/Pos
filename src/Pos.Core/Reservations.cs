namespace Pos.Core;

public enum ReservationKind { Booking, Waitlist }
public enum ReservationSource { Phone, WalkIn, Social, Website, Other }
public enum ReservationStatus { Booked, Confirmed, Arrived, Waiting, Seated, Completed, Cancelled, NoShow }
public enum ReservationAuditAction { Created, Updated, StatusChanged, ConflictOverridden, Seated, DepositReceived, DepositApplied, DepositRefunded, DepositForfeited }
public enum DepositEntryType { Received, Applied, Refunded, Forfeited }
public enum DepositTenderMethod { Cash = 0, BankTransfer = 1, Card = 2, DepositBalance = 4 }

public sealed record Reservation(
    string Id,
    ReservationKind Kind,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    int PartySize,
    string CustomerName,
    string Phone,
    ReservationSource Source,
    ReservationStatus Status,
    string Note = "",
    string? AreaId = null,
    string? AreaName = null,
    string? TableId = null,
    string? TableName = null,
    string? CustomerId = null,
    string? OpenBillId = null,
    string? OrderCode = null,
    DateTimeOffset? CreatedAt = null,
    DateTimeOffset? UpdatedAt = null)
{
    public static Reservation Create(ReservationKind kind, DateTimeOffset startsAt, DateTimeOffset endsAt,
        int partySize, string customerName, string phone, ReservationSource source, string note = "",
        string? areaId = null, string? areaName = null, string? tableId = null, string? tableName = null, string? customerId = null) =>
        Normalize(new(Guid.NewGuid().ToString("N"), kind, startsAt, endsAt, partySize, customerName, phone, source,
            kind == ReservationKind.Waitlist ? ReservationStatus.Waiting : ReservationStatus.Booked, note,
            areaId, areaName, tableId, tableName, customerId, CreatedAt: DateTimeOffset.Now, UpdatedAt: DateTimeOffset.Now));

    public static Reservation Normalize(Reservation value)
    {
        if (string.IsNullOrWhiteSpace(value.Id)) throw new InvalidOperationException("Booking phải có mã định danh.");
        if (value.PartySize is < 1 or > 100) throw new InvalidOperationException("Số khách phải từ 1 đến 100.");
        var name = value.CustomerName.Trim();
        if (name.Length is < 1 or > 120) throw new InvalidOperationException("Tên khách phải từ 1 đến 120 ký tự.");
        var phone = CustomerPrivacy.NormalizePhone(value.Phone);
        if (phone.Length < 8) throw new InvalidOperationException("Số điện thoại khách hàng không hợp lệ.");
        if (value.EndsAt <= value.StartsAt) throw new InvalidOperationException("Giờ kết thúc phải sau giờ bắt đầu.");
        if (value.EndsAt - value.StartsAt > TimeSpan.FromHours(24)) throw new InvalidOperationException("Booking không được dài quá 24 giờ.");
        if (value.Kind == ReservationKind.Waitlist && value.Status is not (ReservationStatus.Waiting or ReservationStatus.Arrived or ReservationStatus.Seated or ReservationStatus.Completed or ReservationStatus.Cancelled))
            throw new InvalidOperationException("Trạng thái waitlist không hợp lệ.");
        return value with
        {
            Id = value.Id.Trim(), CustomerName = name, Phone = phone, Note = value.Note.Trim(),
            AreaId = Clean(value.AreaId), AreaName = Clean(value.AreaName), TableId = Clean(value.TableId),
            TableName = Clean(value.TableName), CustomerId = Clean(value.CustomerId), OpenBillId = Clean(value.OpenBillId),
            OrderCode = Clean(value.OrderCode), CreatedAt = value.CreatedAt ?? DateTimeOffset.Now, UpdatedAt = DateTimeOffset.Now
        };
    }

    public bool Overlaps(Reservation other) => TableId is not null && TableId == other.TableId && StartsAt < other.EndsAt && other.StartsAt < EndsAt;
    public string MaskedPhone => CustomerPrivacy.MaskPhone(Phone);
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed record ReservationSnapshot(string Id, string CustomerName, string MaskedPhone,
    string? TableId, string? TableName, string? AreaId, string? AreaName, decimal DepositBalance);

public sealed record ReservationListItem(string Id, ReservationKind Kind, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
    int PartySize, string CustomerName, string MaskedPhone, ReservationSource Source, ReservationStatus Status,
    string Note, string? AreaName, string? TableName, decimal DepositBalance, string? OpenBillId = null, string? OrderCode = null);

public sealed record ReservationAuditEvent(string Id, string ReservationId, ReservationAuditAction Action,
    DateTimeOffset OccurredAt, string ActorId, string Details = "", string? Reason = null);

public sealed record DepositLedgerEntry(string Id, string ReservationId, DepositEntryType Type, decimal Amount,
    DepositTenderMethod Method, DateTimeOffset OccurredAt, string ActorId, string ActorName, string WorkSessionId,
    string IdempotencyKey, string Reference = "", string Reason = "", string? OrderCode = null)
{
    public decimal LiabilityDelta => Type == DepositEntryType.Received ? Amount : -Amount;
}

public sealed record ReservationSaveCommand(Reservation Reservation, bool OverrideConflict = false, string OverrideReason = "");
public sealed record ReservationTransitionCommand(string ReservationId, ReservationStatus Status, string Reason = "",
    string? TableId = null, string? TableName = null, string? AreaId = null, string? AreaName = null,
    string? OpenBillId = null, string? OrderCode = null);
public sealed record DepositCommand(string ReservationId, decimal Amount, DepositTenderMethod Method,
    string IdempotencyKey, string Reference = "", string Reason = "");

public interface IReservationStore
{
    Task<IReadOnlyList<ReservationListItem>> TimelineAsync(DateOnly date, string search = "", CancellationToken cancellationToken = default);
    Task<Reservation?> FindAsync(string id, CancellationToken cancellationToken = default);
    Task<Reservation> SaveAsync(Reservation reservation, string actorId, bool allowConflictOverride, string overrideReason, CancellationToken cancellationToken = default);
    Task<Reservation> TransitionAsync(ReservationTransitionCommand command, string actorId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReservationAuditEvent>> AuditAsync(string reservationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DepositLedgerEntry>> DepositsAsync(string reservationId, CancellationToken cancellationToken = default);
    Task<decimal> DepositBalanceAsync(string reservationId, CancellationToken cancellationToken = default);
    Task<DepositLedgerEntry> RecordDepositAsync(DepositEntryType type, DepositCommand command, string actorId,
        string actorName, string workSessionId, CancellationToken cancellationToken = default);
}

public interface IReservationService
{
    Task<IReadOnlyList<ReservationListItem>> TimelineAsync(DateOnly date, string search = "", CancellationToken cancellationToken = default);
    Task<Reservation?> FindAsync(string id, CancellationToken cancellationToken = default);
    Task<Reservation> SaveAsync(ReservationSaveCommand command, CancellationToken cancellationToken = default);
    Task<Reservation> TransitionAsync(ReservationTransitionCommand command, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReservationAuditEvent>> AuditAsync(string reservationId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DepositLedgerEntry>> DepositsAsync(string reservationId, CancellationToken cancellationToken = default);
    Task<decimal> DepositBalanceAsync(string reservationId, CancellationToken cancellationToken = default);
    Task<DepositLedgerEntry> ReceiveDepositAsync(DepositCommand command, CancellationToken cancellationToken = default);
    Task<DepositLedgerEntry> RefundDepositAsync(DepositCommand command, CancellationToken cancellationToken = default);
    Task<DepositLedgerEntry> ForfeitDepositAsync(DepositCommand command, CancellationToken cancellationToken = default);
}

public sealed class ReservationService(IReservationStore store, AuthSession auth) : IReservationService
{
    public Task<IReadOnlyList<ReservationListItem>> TimelineAsync(DateOnly date, string search = "", CancellationToken cancellationToken = default)
    { RequireView(); return store.TimelineAsync(date, search.Trim(), cancellationToken); }

    public Task<Reservation?> FindAsync(string id, CancellationToken cancellationToken = default)
    { Require(PosPermission.ReservationsManage); return store.FindAsync(id.Trim(), cancellationToken); }

    public Task<Reservation> SaveAsync(ReservationSaveCommand command, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.ReservationsManage);
        var allowOverride = command.OverrideConflict && auth.HasPermission(PosPermission.ReservationsOverride);
        if (command.OverrideConflict && !allowOverride) throw new UnauthorizedAccessException("Tài khoản không có quyền ghi đè xung đột booking.");
        if (allowOverride && string.IsNullOrWhiteSpace(command.OverrideReason)) throw new InvalidOperationException("Lý do ghi đè xung đột là bắt buộc.");
        return store.SaveAsync(Reservation.Normalize(command.Reservation), Actor.Id, allowOverride, command.OverrideReason.Trim(), cancellationToken);
    }

    public Task<Reservation> TransitionAsync(ReservationTransitionCommand command, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.ReservationsManage);
        if ((command.Status is ReservationStatus.Cancelled or ReservationStatus.NoShow) && string.IsNullOrWhiteSpace(command.Reason))
            throw new InvalidOperationException("Lý do hủy/no-show là bắt buộc.");
        return store.TransitionAsync(command, Actor.Id, cancellationToken);
    }

    public Task<IReadOnlyList<ReservationAuditEvent>> AuditAsync(string reservationId, CancellationToken cancellationToken = default)
    { RequireView(); return store.AuditAsync(reservationId.Trim(), cancellationToken); }

    public Task<IReadOnlyList<DepositLedgerEntry>> DepositsAsync(string reservationId, CancellationToken cancellationToken = default)
    { RequireView(); return store.DepositsAsync(reservationId.Trim(), cancellationToken); }

    public Task<decimal> DepositBalanceAsync(string reservationId, CancellationToken cancellationToken = default)
    { RequireView(); return store.DepositBalanceAsync(reservationId.Trim(), cancellationToken); }

    public Task<DepositLedgerEntry> ReceiveDepositAsync(DepositCommand command, CancellationToken cancellationToken = default) =>
        RecordDepositAsync(DepositEntryType.Received, command, cancellationToken);
    public Task<DepositLedgerEntry> RefundDepositAsync(DepositCommand command, CancellationToken cancellationToken = default) =>
        RecordDepositAsync(DepositEntryType.Refunded, command, cancellationToken);
    public Task<DepositLedgerEntry> ForfeitDepositAsync(DepositCommand command, CancellationToken cancellationToken = default) =>
        RecordDepositAsync(DepositEntryType.Forfeited, command, cancellationToken);

    private Task<DepositLedgerEntry> RecordDepositAsync(DepositEntryType type, DepositCommand command, CancellationToken cancellationToken)
    {
        Require(PosPermission.ReservationsDeposits);
        var session = auth.WorkSession is { Status: WorkSessionStatus.Open } current
            ? current : throw new InvalidOperationException("Vui lòng mở ca trước khi thao tác tiền cọc.");
        if (command.Amount <= 0 || decimal.Round(command.Amount, 0) != command.Amount)
            throw new InvalidOperationException("Số tiền cọc phải là số nguyên dương theo VND.");
        if (string.IsNullOrWhiteSpace(command.IdempotencyKey)) throw new InvalidOperationException("Thiếu mã chống tạo trùng cho tiền cọc.");
        if (type == DepositEntryType.Received && command.Method is not DepositTenderMethod.Cash && string.IsNullOrWhiteSpace(command.Reference))
            throw new InvalidOperationException("Mã tham chiếu là bắt buộc với tiền cọc điện tử.");
        if (type != DepositEntryType.Received && string.IsNullOrWhiteSpace(command.Reason))
            throw new InvalidOperationException("Lý do hoàn/khấu trừ tiền cọc là bắt buộc.");
        return store.RecordDepositAsync(type, command, Actor.Id, Actor.DisplayName, session.Id, cancellationToken);
    }

    private UserAccount Actor => auth.User ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn.");
    private void RequireView()
    {
        if (!auth.HasPermission(PosPermission.ReservationsView) && !auth.HasPermission(PosPermission.ReservationsManage)
            && !auth.HasPermission(PosPermission.ReservationsDeposits))
            throw new UnauthorizedAccessException("Tài khoản không có quyền xem booking.");
    }
    private void Require(PosPermission permission)
    { if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException("Tài khoản không có quyền thao tác booking."); }
}

public static class ReservationTransitions
{
    public static bool CanTransition(ReservationStatus from, ReservationStatus to) => from == to || (from, to) switch
    {
        (ReservationStatus.Booked, ReservationStatus.Confirmed or ReservationStatus.Arrived or ReservationStatus.Cancelled or ReservationStatus.NoShow) => true,
        (ReservationStatus.Confirmed, ReservationStatus.Arrived or ReservationStatus.Cancelled or ReservationStatus.NoShow) => true,
        (ReservationStatus.Arrived, ReservationStatus.Seated or ReservationStatus.Cancelled or ReservationStatus.NoShow) => true,
        (ReservationStatus.Waiting, ReservationStatus.Arrived or ReservationStatus.Seated or ReservationStatus.Cancelled) => true,
        (ReservationStatus.Seated, ReservationStatus.Completed) => true,
        _ => false
    };
}
