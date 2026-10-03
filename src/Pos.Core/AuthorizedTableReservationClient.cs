namespace Pos.Core;

/// <summary>Local shell adapter that applies the same actor/shift/module policy as LAN handlers.</summary>
public sealed class AuthorizedTableReservationClient(
    ILanTableReservationStore inner,
    IPosSession session,
    ISubscriptionWriteAccess subscription) : ITableReservationClient
{
    public Task<LanTableReservationResult> ReserveAsync(LanReserveTableCommand command) =>
        WriteAsync((actor, shift) => inner.ReserveAsync(command, actor, shift));

    public Task<LanTableReservationResult> MoveAsync(LanMoveTableReservationCommand command) =>
        WriteAsync((actor, shift) => inner.MoveAsync(command, actor, shift));

    public Task<LanTableReservationResult> ReleaseAsync(LanReleaseTableReservationCommand command) =>
        WriteAsync((actor, shift) => inner.ReleaseAsync(command, actor, shift));

    public async Task<LanTableReservationResult?> FindAsync(Guid reservationId)
    {
        var (actor, shift) = Actor();
        await subscription.RequireAsync(LicenseModules.Tables);
        return await inner.FindAsync(reservationId, actor, shift);
    }

    private async Task<LanTableReservationResult> WriteAsync(
        Func<string, string, Task<LanTableReservationResult>> operation)
    {
        var (actor, shift) = Actor();
        await subscription.RequireAsync(LicenseModules.Tables);
        return await operation(actor, shift);
    }

    private (string Actor, string Shift) Actor()
    {
        if (session.User is null || !session.HasPermission(PosPermission.SalesAccess))
            throw new UnauthorizedAccessException("Tài khoản không có quyền bán hàng.");
        if (session.WorkSession is null)
            throw new UnauthorizedAccessException("Hãy mở ca trước khi giữ bàn.");
        return (session.User.Id, session.WorkSession.Id);
    }
}
