namespace Pos.Core;

public enum WorkSessionStatus { Open, Closed }

public sealed record ShiftPaymentTotals(decimal Cash, decimal QrTransfer, decimal Card, decimal EWallet, decimal Other)
{
    public decimal NonCash => QrTransfer + Card + EWallet + Other;
}

public sealed record CloseShiftOrderLine(
    string OrderCode,
    DateTimeOffset PaidAt,
    decimal Total,
    PaymentMethod Method,
    ShiftPaymentTotals Payments,
    string SafeReference = "");

public sealed record CloseShiftReport(
    string Id,
    string WorkSessionId,
    DateOnly BusinessDate,
    WorkShift Shift,
    string CashierId,
    string CashierName,
    string RoleId,
    string RoleName,
    DateTimeOffset OpenedAt,
    DateTimeOffset ClosedAt,
    string ClosedByUserId,
    string ClosedByName,
    long OpeningCash,
    long SystemCash,
    long ActualCash,
    long CashDifference,
    int PaidOrderCount,
    int CancelledOrderCount,
    int RefundedOrderCount,
    decimal GrossRevenue,
    decimal NetRevenue,
    ShiftPaymentTotals PaymentTotals,
    IReadOnlyList<CloseShiftOrderLine> Lines,
    string Note,
    DateTimeOffset CreatedAt,
    int CalculationVersion = 1,
    string ShiftTemplateId = "",
    string ShiftCode = "",
    string ShiftName = "",
    TimeOnly? ShiftStartsAt = null,
    TimeOnly? ShiftEndsAt = null)
{
    public string ShiftDisplayName => string.IsNullOrWhiteSpace(ShiftName) ? AccessPolicy.ShiftLabel(Shift) : ShiftName;
}

public sealed record CloseShiftDraft(
    WorkSession Session,
    long SystemCash,
    int PaidOrderCount,
    int CancelledOrderCount,
    int RefundedOrderCount,
    decimal GrossRevenue,
    decimal NetRevenue,
    ShiftPaymentTotals PaymentTotals,
    IReadOnlyList<CloseShiftOrderLine> Lines,
    DateTimeOffset CalculatedAt)
{
    public long Difference(long actualCash) => actualCash - SystemCash;
}

public sealed record CloseShiftResult(bool Success, CloseShiftReport? Report = null, string? Error = null)
{
    public static CloseShiftResult Ok(CloseShiftReport report) => new(true, report);
    public static CloseShiftResult Fail(string error) => new(false, null, error);
}

public interface ICloseShiftStore
{
    Task<CloseShiftReport?> FindBySessionAsync(string workSessionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CloseShiftReport>> ByBusinessDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default);
    Task<CloseShiftReport> SaveClosedAsync(CloseShiftReport report, CancellationToken cancellationToken = default);
}

public interface ICloseShiftService
{
    Task<CloseShiftDraft> DraftCurrentAsync(CancellationToken cancellationToken = default);
    Task<CloseShiftResult> CloseCurrentAsync(long actualCash, string note, DateTimeOffset draftCalculatedAt, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CloseShiftReport>> ReportsByDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default);
}

public sealed class CloseShiftService(IOrderStore orders, ICloseShiftStore closeShifts, IWorkSessionStore workSessions, AuthSession auth, ICashLedgerStore? cashLedger = null, IFinancialCorrectionStore? corrections = null) : ICloseShiftService
{
    public const long MaxActualCash = 999_999_999_999;

    public async Task<CloseShiftDraft> DraftCurrentAsync(CancellationToken cancellationToken = default)
    {
        var session = RequireOpenSession();
        return await BuildDraftAsync(session, cancellationToken);
    }

    public async Task<CloseShiftResult> CloseCurrentAsync(long actualCash, string note, DateTimeOffset draftCalculatedAt, CancellationToken cancellationToken = default)
    {
        if (actualCash < 0) return CloseShiftResult.Fail("Tiền mặt thực tế không được nhỏ hơn 0 ₫.");
        if (actualCash > MaxActualCash) return CloseShiftResult.Fail($"Tiền mặt thực tế không được vượt quá {Money.Format(MaxActualCash)}.");

        var session = RequireOpenSession();
        var existing = await closeShifts.FindBySessionAsync(session.Id, cancellationToken);
        if (existing is not null)
        {
            auth.ClearWorkSessionIf(session.Id);
            return CloseShiftResult.Ok(existing);
        }

        var draft = await BuildDraftAsync(session, cancellationToken);
        if (draft.CalculatedAt > draftCalculatedAt)
            return CloseShiftResult.Fail("Số liệu ca đã thay đổi. Vui lòng làm mới trước khi kết ca.");

        var difference = actualCash - draft.SystemCash;
        var cleanNote = note.Trim();
        if (difference != 0 && cleanNote.Length == 0)
            return CloseShiftResult.Fail("Vui lòng nhập ghi chú lý do khi tiền mặt thực tế lệch với hệ thống.");

        var now = DateTimeOffset.Now;
        var user = auth.User ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn.");
        var report = new CloseShiftReport(
            Guid.NewGuid().ToString("N"), session.Id, session.BusinessDate, session.Shift,
            session.UserId, session.DisplayName, session.RoleId, session.RoleName, session.OpenedAt, now,
            user.Id, user.DisplayName, session.OpeningCash, draft.SystemCash, actualCash, difference,
            draft.PaidOrderCount, draft.CancelledOrderCount, draft.RefundedOrderCount, draft.GrossRevenue,
            draft.NetRevenue, draft.PaymentTotals, draft.Lines, cleanNote, now, 2,
            session.ShiftTemplateId, session.ShiftCode, session.ShiftName, session.ShiftStartsAt, session.ShiftEndsAt);

        try
        {
            var saved = await closeShifts.SaveClosedAsync(report, cancellationToken);
            await workSessions.MarkClosedAsync(session.Id, saved.ClosedAt, saved.ClosedByUserId, cancellationToken);
            auth.ClearWorkSessionIf(session.Id);
            return CloseShiftResult.Ok(saved);
        }
        catch (InvalidOperationException ex)
        {
            var saved = await closeShifts.FindBySessionAsync(session.Id, cancellationToken);
            if (saved is not null)
            {
                auth.ClearWorkSessionIf(session.Id);
                return CloseShiftResult.Ok(saved);
            }
            return CloseShiftResult.Fail(ex.Message);
        }
    }

    public async Task<IReadOnlyList<CloseShiftReport>> ReportsByDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.ReportsHistory) && !auth.HasPermission(PosPermission.ReportsOrders))
            throw new UnauthorizedAccessException("Tài khoản không có quyền xem báo cáo ca.");
        return await closeShifts.ByBusinessDateAsync(businessDate, cancellationToken);
    }

    private async Task<CloseShiftDraft> BuildDraftAsync(WorkSession session, CancellationToken cancellationToken = default)
    {
        var all = await orders.ByDateAsync(session.BusinessDate);
        var sessionOrders = all.Where(order => order.WorkSessionId == session.Id).ToList();
        var paid = sessionOrders.Where(order => order.Status == OrderStatus.Paid).ToList();
        var totals = paid.SelectMany(SucceededPayments).Aggregate(new ShiftPaymentTotals(0, 0, 0, 0, 0), Add);
        var cashMovements = cashLedger is null ? [] : await cashLedger.BySessionAsync(session.Id, cancellationToken);
        var ledgerSummary = CashLedgerCalculator.Summarize(cashMovements);
        var hasCompleteLedger = cashMovements.Any(x => x.Type is CashMovementType.CashSale or CashMovementType.Change)
            || totals.Cash == 0m;
        var expected = hasCompleteLedger
            ? ledgerSummary.ExpectedCash
            : session.OpeningCash + totals.Cash + ledgerSummary.PaidIn - ledgerSummary.PaidOut - ledgerSummary.CashRefunds;
        var systemCash = checked((long)decimal.Round(expected, 0, MidpointRounding.AwayFromZero));
        var lines = paid.OrderBy(order => order.PlacedAt).Select(ToLine).ToList();
        var financialCorrections = corrections is null ? [] : (await corrections.SearchAsync(session.BusinessDate, session.BusinessDate, cancellationToken))
            .Where(x => x.WorkSessionId == session.Id).ToArray();
        var grossRevenue = paid.Sum(order => order.Total);
        var adjustmentTotal = financialCorrections.Sum(x => x.Amount);
        var lastChange = sessionOrders.Select(order => order.PlacedAt).Concat(financialCorrections.Select(x => x.CreatedAt)).DefaultIfEmpty(session.OpenedAt).Max();
        return new CloseShiftDraft(session, systemCash, paid.Count,
            sessionOrders.Count(order => order.Status == OrderStatus.Cancelled),
            financialCorrections.Select(x => x.OrderCode).Distinct(StringComparer.Ordinal).Count(),
            grossRevenue, grossRevenue - adjustmentTotal, totals, lines, lastChange);
    }

    private WorkSession RequireOpenSession()
    {
        if (!auth.HasPermission(PosPermission.SalesCheckout)) throw new UnauthorizedAccessException("Tài khoản không có quyền kết ca.");
        var session = auth.WorkSession;
        if (auth.User is null || session is null || session.Status != WorkSessionStatus.Open)
            throw new InvalidOperationException("Vui lòng đăng nhập và mở ca trước khi kết ca.");
        return session;
    }

    private static IEnumerable<PaymentLine> SucceededPayments(Order order) =>
        order.Payments.Count == 0
            ? [new PaymentLine("legacy-" + order.Code, order.Method, order.Total, order.Tendered, order.Change, PaymentLineStatus.Succeeded, PaymentConfirmationSource.Manual, order.PlacedAt, order.CashierId ?? "legacy")]
            : order.Payments.Where(line => line.Status == PaymentLineStatus.Succeeded);

    private static CloseShiftOrderLine ToLine(Order order) => new(order.Code, order.PlacedAt, order.Total, order.Method,
        SucceededPayments(order).Aggregate(new ShiftPaymentTotals(0, 0, 0, 0, 0), Add),
        string.Join(" · ", SucceededPayments(order).Select(line => line.Reference).Where(reference => !string.IsNullOrWhiteSpace(reference))));

    private static ShiftPaymentTotals Add(ShiftPaymentTotals totals, PaymentLine line) => line.Method switch
    {
        PaymentMethod.Cash => totals with { Cash = totals.Cash + line.Amount },
        PaymentMethod.QrTransfer => totals with { QrTransfer = totals.QrTransfer + line.Amount },
        PaymentMethod.Card => totals with { Card = totals.Card + line.Amount },
        PaymentMethod.EWallet => totals with { EWallet = totals.EWallet + line.Amount },
        _ => totals with { Other = totals.Other + line.Amount }
    };
}
