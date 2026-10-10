using Pos.Core;
using Pos.Data;

namespace Pos.App;

/// <summary>
/// LAN exposes only compensating operations here. New loyalty holds are created atomically with the authoritative
/// draft in SqliteOpenBillStore; callers never submit ledger rows, actor/shift IDs, policy values, or timestamps.
/// </summary>
public sealed class LanLoyaltyReservationService(IPosSession session, SqliteOpenBillStore bills) : ILanLoyaltyReservationService
{
    public async Task<LanLoyaltyReservationReleaseOutcome> ReleaseOwnPendingAsync(string orderCode, string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await session.RefreshAsync().ConfigureAwait(false);
        if (!session.IsAuthenticated || session.User is not { IsActive: true, RoleIsActive: true } actor ||
            !actor.Permissions.Contains(PosPermission.SalesAccess) && !actor.Permissions.Contains(PosPermission.SalesCheckout))
            throw new UnauthorizedAccessException("Tài khoản không có quyền hoàn tác đổi điểm.");
        return await bills.ReleasePendingLoyaltyReservationAsync(orderCode, actor.Id,
            session.WorkSession?.Id, "Thu ngân hủy đổi điểm trước khi thanh toán", idempotencyKey)
            .ConfigureAwait(false);
    }

    public async Task<LanLoyaltyReservationReleaseOutcome> RecoverPendingAsync(string orderCode, string reason, string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await session.RefreshAsync().ConfigureAwait(false);
        if (!session.IsAuthenticated || session.User is not { IsActive: true, RoleIsActive: true } actor ||
            !actor.Permissions.Contains(PosPermission.PromotionsManage))
            throw new UnauthorizedAccessException("Tài khoản không có quyền phục hồi reservation loyalty.");
        if (session.WorkSession is not { } shift)
            throw new UnauthorizedAccessException("Cần mở ca để ghi nhận phục hồi loyalty.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length < 3 || reason.Length > 500)
            throw new ArgumentException("Lý do phục hồi cần từ 3 đến 500 ký tự.", nameof(reason));
        return await bills.ReleasePendingLoyaltyReservationAsync(orderCode, actor.Id,
            shift.Id, reason.Trim(), idempotencyKey, managerRecovery: true).ConfigureAwait(false);
    }
}
