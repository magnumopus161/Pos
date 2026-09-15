namespace Pos.Core;

public enum CashMovementType
{
    OpeningCash,
    CashSale,
    Change,
    PaidIn,
    PaidOut,
    CashRefund,
    CustomerDeposit,
    CustomerDepositRefund,
    ClosingCount,
    Reversal
}

public sealed record CashMovement(
    string Id,
    CashMovementType Type,
    decimal Amount,
    string Category,
    string Reason,
    string ActorId,
    string ActorName,
    string WorkSessionId,
    DateTimeOffset CreatedAt,
    string? OrderCode = null,
    string? ReversesMovementId = null,
    string IdempotencyKey = "",
    string? ApprovedById = null,
    string? ApprovedByName = null)
{
    public decimal ExpectedCashDelta => Type switch
    {
        CashMovementType.OpeningCash or CashMovementType.CashSale or CashMovementType.PaidIn or CashMovementType.CustomerDeposit => Amount,
        CashMovementType.Change or CashMovementType.PaidOut or CashMovementType.CashRefund or CashMovementType.CustomerDepositRefund => -Amount,
        CashMovementType.Reversal => Amount,
        _ => 0m
    };
}

public sealed record CashLedgerSummary(
    decimal OpeningCash,
    decimal CashSales,
    decimal Change,
    decimal PaidIn,
    decimal PaidOut,
    decimal CashRefunds,
    decimal Reversals,
    decimal ExpectedCash,
    decimal? ClosingCount = null);

public interface ICashLedgerStore
{
    Task<CashMovement> AddAsync(CashMovement movement, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CashMovement>> BySessionAsync(string workSessionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CashMovement>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CashMovementType? type = null, string? workSessionId = null, CancellationToken cancellationToken = default);
    Task<CashMovement?> FindAsync(string id, CancellationToken cancellationToken = default);
}

public interface ICashLedgerService
{
    Task<CashMovement> RecordAsync(CashMovementType type, decimal amount, string category, string reason,
        string? approvalUsername = null, string? approvalPassword = null, string? idempotencyKey = null,
        CancellationToken cancellationToken = default);
    Task<CashMovement> ReverseAsync(string movementId, string reason,
        string? approvalUsername = null, string? approvalPassword = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CashMovement>> CurrentSessionAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CashMovement>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CashMovementType? type = null, CancellationToken cancellationToken = default);
}

public sealed class CashLedgerService(ICashLedgerStore store, AuthSession auth, ManagerApprovalService approvals) : ICashLedgerService
{
    public const decimal ManagerApprovalThreshold = 5_000_000m;

    public async Task<CashMovement> RecordAsync(CashMovementType type, decimal amount, string category, string reason,
        string? approvalUsername = null, string? approvalPassword = null, string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        Require(PosPermission.CashLedgerCreate);
        if (type is not (CashMovementType.PaidIn or CashMovementType.PaidOut))
            throw new InvalidOperationException("Chỉ được ghi thu hoặc chi ngoài bán hàng từ màn hình sổ quỹ.");
        if (amount <= 0 || decimal.Round(amount, 0) != amount)
            throw new InvalidOperationException("Số tiền phải là số nguyên dương theo VND.");
        var cleanCategory = category.Trim();
        var cleanReason = reason.Trim();
        if (cleanCategory.Length == 0) throw new InvalidOperationException("Loại thu/chi là bắt buộc.");
        if (cleanReason.Length == 0) throw new InvalidOperationException("Lý do thu/chi là bắt buộc.");
        var session = RequireOpenSession();
        var actor = auth.User!;
        UserAccount? approver = null;
        if (amount >= ManagerApprovalThreshold && !auth.HasPermission(PosPermission.CashLedgerReverse))
        {
            if (string.IsNullOrWhiteSpace(approvalUsername) || string.IsNullOrWhiteSpace(approvalPassword))
                throw new UnauthorizedAccessException("Khoản thu/chi từ 5.000.000 ₫ cần quản lý phê duyệt.");
            approver = await approvals.ApproveAsync(approvalUsername, approvalPassword, PosPermission.CashLedgerReverse, cancellationToken);
        }
        var key = string.IsNullOrWhiteSpace(idempotencyKey) ? $"cash-manual:{Guid.NewGuid():N}" : idempotencyKey.Trim();
        return await store.AddAsync(new CashMovement(Guid.NewGuid().ToString("N"), type, amount, cleanCategory, cleanReason,
            actor.Id, actor.DisplayName, session.Id, DateTimeOffset.Now, IdempotencyKey: key,
            ApprovedById: approver?.Id, ApprovedByName: approver?.DisplayName), cancellationToken);
    }

    public async Task<CashMovement> ReverseAsync(string movementId, string reason,
        string? approvalUsername = null, string? approvalPassword = null, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.CashLedgerReverse);
        var cleanReason = reason.Trim();
        if (cleanReason.Length == 0) throw new InvalidOperationException("Lý do đảo bút toán là bắt buộc.");
        var original = await store.FindAsync(movementId, cancellationToken) ?? throw new InvalidOperationException("Bút toán không tồn tại.");
        if (original.Type is CashMovementType.Reversal or CashMovementType.ClosingCount)
            throw new InvalidOperationException("Không thể đảo bút toán này.");
        var session = RequireOpenSession();
        if (original.WorkSessionId != session.Id) throw new InvalidOperationException("Chỉ được đảo bút toán trong ca hiện tại.");
        var existing = (await store.BySessionAsync(session.Id, cancellationToken)).FirstOrDefault(x => x.ReversesMovementId == original.Id);
        if (existing is not null) return existing;
        var actor = auth.User!;
        return await store.AddAsync(new CashMovement(Guid.NewGuid().ToString("N"), CashMovementType.Reversal,
            -original.ExpectedCashDelta, "Đảo bút toán", cleanReason, actor.Id, actor.DisplayName, session.Id,
            DateTimeOffset.Now, original.OrderCode, original.Id, $"cash-reversal:{original.Id}"), cancellationToken);
    }

    public Task<IReadOnlyList<CashMovement>> CurrentSessionAsync(CancellationToken cancellationToken = default)
    {
        Require(PosPermission.CashLedgerView);
        return store.BySessionAsync(RequireOpenSession().Id, cancellationToken);
    }

    public Task<IReadOnlyList<CashMovement>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CashMovementType? type = null, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.CashLedgerView);
        return store.SearchAsync(from, through, type, null, cancellationToken);
    }

    private WorkSession RequireOpenSession() => auth.WorkSession is { Status: WorkSessionStatus.Open } session
        ? session : throw new InvalidOperationException("Vui lòng mở ca trước khi thao tác sổ quỹ.");
    private void Require(PosPermission permission) { if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException("Tài khoản không có quyền thao tác sổ quỹ."); }
}

public static class CashLedgerCalculator
{
    public static CashLedgerSummary Summarize(IEnumerable<CashMovement> movements)
    {
        var rows = movements.ToList();
        decimal Sum(CashMovementType type) => rows.Where(x => x.Type == type).Sum(x => x.Amount);
        return new(Sum(CashMovementType.OpeningCash), Sum(CashMovementType.CashSale), Sum(CashMovementType.Change),
            Sum(CashMovementType.PaidIn), Sum(CashMovementType.PaidOut), Sum(CashMovementType.CashRefund),
            Sum(CashMovementType.Reversal), rows.Sum(x => x.ExpectedCashDelta),
            rows.Where(x => x.Type == CashMovementType.ClosingCount).OrderByDescending(x => x.CreatedAt).Select(x => (decimal?)x.Amount).FirstOrDefault());
    }
}

public enum FinancialCorrectionType { Void, FullRefund, PartialRefund }

public sealed record FinancialCorrectionLine(int OrderLineIndex, string ProductId, string ProductName, int Quantity, decimal Amount);

public sealed record FinancialCorrection(
    string Id,
    string OrderCode,
    FinancialCorrectionType Type,
    decimal Amount,
    PaymentMethod RefundMethod,
    IReadOnlyList<FinancialCorrectionLine> Lines,
    string Reason,
    string ActorId,
    string ActorName,
    string WorkSessionId,
    DateTimeOffset CreatedAt,
    string? ApprovedById = null,
    string? ApprovedByName = null,
    string IdempotencyKey = "",
    bool RequiresInvoiceCorrection = false);

public sealed record FinancialCorrectionRequest(
    string OrderCode,
    FinancialCorrectionType Type,
    decimal Amount,
    PaymentMethod RefundMethod,
    IReadOnlyList<FinancialCorrectionLine> Lines,
    string Reason,
    string IdempotencyKey,
    string? ApprovalUsername = null,
    string? ApprovalPassword = null);

public interface IFinancialCorrectionStore
{
    Task<Order?> FindOrderAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FinancialCorrection>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FinancialCorrection>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CancellationToken cancellationToken = default);
    Task<FinancialCorrection> ApplyAsync(FinancialCorrection correction, Order original, CancellationToken cancellationToken = default);
}

public interface IFinancialCorrectionService
{
    Task<Order?> FindOrderAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<FinancialCorrection> CorrectAsync(FinancialCorrectionRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FinancialCorrection>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FinancialCorrection>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CancellationToken cancellationToken = default);
}

public sealed class FinancialCorrectionService(IFinancialCorrectionStore store, AuthSession auth, ManagerApprovalService approvals) : IFinancialCorrectionService
{
    public Task<Order?> FindOrderAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        RequireView();
        return store.FindOrderAsync(orderCode.Trim(), cancellationToken);
    }

    public async Task<FinancialCorrection> CorrectAsync(FinancialCorrectionRequest request, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.FinancialCorrect)) throw new UnauthorizedAccessException("Tài khoản không có quyền hủy/hoàn tiền giao dịch.");
        var actor = auth.User ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn.");
        var session = auth.WorkSession is { Status: WorkSessionStatus.Open } current ? current : throw new InvalidOperationException("Vui lòng mở ca trước khi hủy/hoàn tiền giao dịch.");
        var reason = request.Reason.Trim();
        if (reason.Length == 0) throw new InvalidOperationException("Lý do hủy/hoàn tiền là bắt buộc.");
        var order = await store.FindOrderAsync(request.OrderCode.Trim(), cancellationToken) ?? throw new InvalidOperationException("Không tìm thấy đơn hàng.");
        if (order.Status != OrderStatus.Paid) throw new InvalidOperationException("Chỉ được hủy/hoàn giao dịch đã thanh toán.");
        var prior = await store.ByOrderAsync(order.Code, cancellationToken);
        var remaining = order.Total - prior.Sum(x => x.Amount);
        if (remaining <= 0)
        {
            var retry = prior.FirstOrDefault(x => x.IdempotencyKey == request.IdempotencyKey.Trim());
            return retry ?? throw new InvalidOperationException("Giao dịch đã được hoàn toàn bộ.");
        }
        if (request.Type == FinancialCorrectionType.Void && prior.Count > 0)
            throw new InvalidOperationException("Không thể hủy giao dịch đã có bản điều chỉnh; hãy hoàn phần còn lại.");
        var amount = request.Type is FinancialCorrectionType.Void or FinancialCorrectionType.FullRefund ? remaining : request.Amount;
        if (amount <= 0 || amount > remaining) throw new InvalidOperationException("Số tiền hoàn phải lớn hơn 0 và không vượt số tiền còn có thể hoàn.");
        var lines = request.Type is FinancialCorrectionType.Void or FinancialCorrectionType.FullRefund
            ? RemainingLines(order, prior)
            : AllocateLineAmounts(order, request.Lines);
        ValidateLines(order, lines, prior, request.Type);
        if (request.Type == FinancialCorrectionType.PartialRefund && amount != lines.Sum(x => x.Amount))
            throw new InvalidOperationException("Số tiền hoàn phải khớp tổng các dòng đã chọn.");

        UserAccount? approver = null;
        if (!auth.HasPermission(PosPermission.FinancialApprove))
        {
            if (string.IsNullOrWhiteSpace(request.ApprovalUsername) || string.IsNullOrWhiteSpace(request.ApprovalPassword))
                throw new UnauthorizedAccessException("Thao tác cần quản lý phê duyệt.");
            approver = await approvals.ApproveAsync(request.ApprovalUsername, request.ApprovalPassword, PosPermission.FinancialApprove, cancellationToken);
        }
        var key = request.IdempotencyKey.Trim();
        if (key.Length == 0) throw new InvalidOperationException("Thiếu mã chống tạo trùng cho thao tác.");
        var correction = new FinancialCorrection(Guid.NewGuid().ToString("N"), order.Code, request.Type, amount,
            request.RefundMethod, lines, reason, actor.Id, actor.DisplayName, session.Id, DateTimeOffset.Now,
            approver?.Id, approver?.DisplayName, key);
        return await store.ApplyAsync(correction, order, cancellationToken);
    }

    public Task<IReadOnlyList<FinancialCorrection>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        RequireView(); return store.ByOrderAsync(orderCode, cancellationToken);
    }
    public Task<IReadOnlyList<FinancialCorrection>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CancellationToken cancellationToken = default)
    {
        RequireView(); return store.SearchAsync(from, through, cancellationToken);
    }
    private void RequireView()
    {
        if (!auth.HasPermission(PosPermission.FinancialCorrectionsView) && !auth.HasPermission(PosPermission.FinancialCorrect)
            && !auth.HasPermission(PosPermission.ReportsHistory) && !auth.HasPermission(PosPermission.ReportsOrders))
            throw new UnauthorizedAccessException();
    }

    private static IReadOnlyList<FinancialCorrectionLine> AllocateLineAmounts(Order order, IReadOnlyList<FinancialCorrectionLine> lines)
    {
        var itemGross = order.Items.Sum(x => x.LineTotal);
        return lines.Select(line => line with
        {
            ProductId = line.OrderLineIndex >= 0 && line.OrderLineIndex < order.Items.Count ? order.Items[line.OrderLineIndex].ProductId : line.ProductId,
            ProductName = line.OrderLineIndex >= 0 && line.OrderLineIndex < order.Items.Count ? order.Items[line.OrderLineIndex].Name : line.ProductName,
            Amount = itemGross <= 0 || line.OrderLineIndex < 0 || line.OrderLineIndex >= order.Items.Count ? line.Amount
                : decimal.Round(order.Total * order.Items[line.OrderLineIndex].UnitPrice * line.Quantity / itemGross, 2, MidpointRounding.AwayFromZero)
        }).ToArray();
    }

    private static IReadOnlyList<FinancialCorrectionLine> RemainingLines(Order order, IReadOnlyList<FinancialCorrection> prior) =>
        AllocateLineAmounts(order, order.Items.Select((item, index) =>
        {
            var already = prior.SelectMany(x => x.Lines).Where(x => x.OrderLineIndex == index).Sum(x => x.Quantity);
            var quantity = Math.Max(0, item.Quantity - already);
            return new FinancialCorrectionLine(index, item.ProductId, item.Name, quantity, 0m);
        }).Where(x => x.Quantity > 0).ToArray());

    private static void ValidateLines(Order order, IReadOnlyList<FinancialCorrectionLine> lines, IReadOnlyList<FinancialCorrection> prior, FinancialCorrectionType type)
    {
        if (type == FinancialCorrectionType.PartialRefund && lines.Count == 0) throw new InvalidOperationException("Hoàn một phần phải chọn ít nhất một dòng món.");
        if (lines.GroupBy(x => x.OrderLineIndex).Any(x => x.Count() > 1)) throw new InvalidOperationException("Mỗi dòng món chỉ được chọn một lần.");
        foreach (var line in lines)
        {
            if (line.OrderLineIndex < 0 || line.OrderLineIndex >= order.Items.Count) throw new InvalidOperationException("Dòng món hoàn không hợp lệ.");
            var original = order.Items[line.OrderLineIndex];
            var already = prior.SelectMany(x => x.Lines).Where(x => x.OrderLineIndex == line.OrderLineIndex).Sum(x => x.Quantity);
            if (line.Quantity <= 0 || line.Quantity > original.Quantity - already) throw new InvalidOperationException($"Số lượng hoàn của {original.Name} vượt số lượng còn lại.");
        }
    }
}
