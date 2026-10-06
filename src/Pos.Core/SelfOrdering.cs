using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

public enum SelfOrderRoutingMode { StaffApproval, AutoSendToKitchen }
public enum SelfOrderRequestStatus { Pending, Processing, Accepted, SentToKitchen, Rejected }

public sealed record SelfOrderSession(
    string Id,
    string TableId,
    string TokenHash,
    DateTimeOffset IssuedAt,
    DateTimeOffset ExpiresAt,
    SelfOrderRoutingMode RoutingMode,
    DateTimeOffset? RevokedAt = null)
{
    public bool IsValidAt(DateTimeOffset now) => RevokedAt is null && now >= IssuedAt;
}

public sealed record SelfOrderSessionIssue(SelfOrderSession Session, string Token, string Url);
public sealed record SelfOrderOption(string GroupId, string GroupLabel, OptionSelectionMode Mode, int Minimum, int Maximum,
    IReadOnlyList<SelfOrderOptionValue> Values);
public sealed record SelfOrderOptionValue(string Id, string Label, decimal PriceAdjustment);
public sealed record SelfOrderMenuItem(string Id, string Name, string Category, decimal DisplayPrice,
    IReadOnlyList<SelfOrderOption> Options);
public sealed record SelfOrderTableChoice(string Id, string AreaName, string Name);
public sealed record SelfOrderMenu(string ShopName, string TableName, DateTimeOffset ExpiresAt,
    IReadOnlyList<SelfOrderMenuItem> Items, IReadOnlyList<SelfOrderTableChoice>? Tables = null);
public sealed record SelfOrderLineInput(string ProductId, int Quantity, IReadOnlyList<string>? OptionValueIds = null, string Note = "");
public sealed record SelfOrderSubmission(string IdempotencyKey, IReadOnlyList<SelfOrderLineInput> Lines, string? TableId = null);

public sealed record SelfOrderRequest(
    string Id,
    string SessionId,
    string TableId,
    string TableName,
    string OrderCode,
    string IdempotencyKey,
    string CartJson,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal ServiceChargeTotal,
    decimal Tax,
    decimal Total,
    SelfOrderRequestStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string Source = "QR tại bàn",
    string? ActorId = null,
    string? RejectionReason = null,
    string? OpenBillId = null,
    string RequestFingerprint = "");

public sealed record SelfOrderAudit(string Id, string RequestId, string Action, string ActorId,
    DateTimeOffset OccurredAt, string SafeDetails);

public interface ISelfOrderStore
{
    Task SaveSessionAsync(SelfOrderSession session, CancellationToken cancellationToken = default);
    Task<SelfOrderSession?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SelfOrderSession>> SessionsAsync(CancellationToken cancellationToken = default);
    Task<SelfOrderRequest> InsertRequestIdempotentlyAsync(SelfOrderRequest request, CancellationToken cancellationToken = default);
    Task<SelfOrderRequest?> FindRequestByIdempotencyAsync(string sessionId, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<SelfOrderRequest?> FindRequestAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SelfOrderRequest>> RequestsAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<bool> TryTransitionAsync(string id, SelfOrderRequestStatus expected, SelfOrderRequest updated,
        SelfOrderAudit audit, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SelfOrderAudit>> AuditAsync(string requestId, CancellationToken cancellationToken = default);
}

public sealed class SelfOrderService(
    ISelfOrderStore store,
    IDiningTableStore tables,
    IProductStore products,
    IOptionGroupStore optionGroups,
    IProductOptionAssignmentStore assignments,
    ISettingsStore settings,
    IPricingStore pricing,
    IOpenBillStore openBills,
    KitchenTicketDispatchService kitchen,
    PromotionEvaluationService? promotions = null,
    TimeProvider? clock = null,
    IDistributionService? distribution = null) : ISelfOrderWorkflow
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    public event EventHandler? RequestsChanged;
    private static readonly UserAccount QrActor = new("self-order", "self-order", "SELF-ORDER", "QR tại bàn",
        UserRole.Cashier, "", new HashSet<PosPermission> { PosPermission.SalesAccess }, true,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch);

    public Task<SelfOrderSessionIssue> IssueAsync(string tableId, TimeSpan lifetime,
        SelfOrderRoutingMode routingMode, string publicBaseUrl, CancellationToken cancellationToken = default) =>
        IssueShopAsync(routingMode, publicBaseUrl, cancellationToken);

    public async Task<SelfOrderSessionIssue> IssueShopAsync(SelfOrderRoutingMode routingMode,
        string publicBaseUrl, CancellationToken cancellationToken = default)
    {
        if (!Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("Địa chỉ public phải là HTTP hoặc HTTPS URL hợp lệ.");
        if (!(await tables.TablesAsync()).Any(item => !item.IsArchived && item.Status != DiningTableStatus.Disabled))
            throw new InvalidOperationException("Chưa có bàn đang hoạt động để khách chọn khi gọi món.");
        var now = _clock.GetUtcNow();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var session = new SelfOrderSession("qr-" + Guid.NewGuid().ToString("N"), "__shop__", HashToken(token), now,
            DateTimeOffset.MaxValue, routingMode);
        await store.SaveSessionAsync(session, cancellationToken);
        var url = new Uri(baseUri, $"order/{token}").ToString();
        return new(session, token, url);
    }

    public async Task<IReadOnlyList<SelfOrderSessionIssue>> IssueAllTablesAsync(SelfOrderRoutingMode routingMode,
        string publicBaseUrl, CancellationToken cancellationToken = default) =>
        [await IssueShopAsync(routingMode, publicBaseUrl, cancellationToken)];

    public async Task RevokeAsync(string sessionId, CancellationToken cancellationToken = default)
    {
        var session = (await store.SessionsAsync(cancellationToken)).SingleOrDefault(item => item.Id == sessionId)
            ?? throw new InvalidOperationException("Không tìm thấy phiên QR.");
        await store.SaveSessionAsync(session with { RevokedAt = _clock.GetUtcNow() }, cancellationToken);
    }

    public async Task<SelfOrderMenu> MenuAsync(string token, string shopName, CancellationToken cancellationToken = default)
    {
        var session = await ValidSessionAsync(token, cancellationToken);
        var activeTables = (await tables.TablesAsync()).Where(item => !item.IsArchived && item.Status != DiningTableStatus.Disabled).ToList();
        if (activeTables.Count == 0) throw new InvalidOperationException("Chưa có bàn đang hoạt động.");
        var areas = await tables.AreasAsync();
        var choices = activeTables
            .OrderBy(item => areas.FirstOrDefault(area => area.Id == item.AreaId)?.SortOrder ?? 0)
            .ThenBy(item => areas.FirstOrDefault(area => area.Id == item.AreaId)?.Name ?? "", StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => new SelfOrderTableChoice(item.Id, areas.FirstOrDefault(area => area.Id == item.AreaId)?.Name ?? "Khu vực", item.Name))
            .ToList();
        var selectedTable = activeTables.FirstOrDefault(item => item.Id == session.TableId) ?? activeTables[0];
        var result = await MenuItemsAsync(selectedTable, cancellationToken);
        return new(shopName.Trim(), session.TableId == "__shop__" ? "Chọn bàn" : selectedTable.Name, session.ExpiresAt, result, choices);
    }

    public async Task<SelfOrderRequest> SubmitAsync(string token, SelfOrderSubmission submission,
        CancellationToken cancellationToken = default)
    {
        var session = await ValidSessionAsync(token, cancellationToken);
        if (string.IsNullOrWhiteSpace(submission.IdempotencyKey) || submission.IdempotencyKey.Trim().Length > 100)
            throw new InvalidOperationException("Thiếu mã chống gửi trùng.");
        if (submission.Lines is null || submission.Lines.Count == 0 || submission.Lines.Count > 30)
            throw new InvalidOperationException("Đơn tự gọi phải có từ 1 đến 30 dòng món.");
        var selectedTableId = string.Equals(session.TableId, "__shop__", StringComparison.Ordinal) ? submission.TableId : session.TableId;
        if (string.IsNullOrWhiteSpace(selectedTableId)) throw new InvalidOperationException("Vui lòng chọn bàn trước khi gửi món.");
        var table = (await tables.TablesAsync()).SingleOrDefault(item => item.Id == selectedTableId && !item.IsArchived && item.Status != DiningTableStatus.Disabled)
            ?? throw new InvalidOperationException("Bàn đã chọn không còn hoạt động.");
        var cart = await BuildCartAsync(table, submission.Lines, cancellationToken);
        var now = _clock.GetUtcNow();
        var id = "self-" + Guid.NewGuid().ToString("N");
        var orderCode = "QR-" + id[^8..].ToUpperInvariant();
        cart.AssignOrderCode(orderCode);
        var request = new SelfOrderRequest(id, session.Id, table.Id, table.Name, orderCode,
            submission.IdempotencyKey.Trim(), JsonSerializer.Serialize(new OpenBillCartSnapshot(cart.Lines, cart.Adjustments,
                cart.VatRate, null, cart.DiningTable)), cart.Subtotal, cart.DiscountTotal, cart.ServiceChargeTotal,
            cart.Tax, cart.Total, SelfOrderRequestStatus.Pending, now, now,
            RequestFingerprint: Fingerprint(cart));
        var replay = await store.FindRequestByIdempotencyAsync(session.Id, request.IdempotencyKey, cancellationToken);
        SelfOrderRequest stored;
        if (replay is not null)
        {
            if (!string.Equals(replay.RequestFingerprint, request.RequestFingerprint, StringComparison.Ordinal))
                throw new InvalidOperationException("Mã chống gửi trùng đã được dùng cho nội dung khác.");
            stored = replay;
        }
        else
        {
            await RequireNewSaleAsync(cancellationToken);
            stored = await store.InsertRequestIdempotentlyAsync(request, cancellationToken);
        }
        RequestsChanged?.Invoke(this, EventArgs.Empty);
        return session.RoutingMode == SelfOrderRoutingMode.AutoSendToKitchen && stored.Status == SelfOrderRequestStatus.Pending
            ? await AcceptAsync(stored.Id, "self-order", cancellationToken: cancellationToken)
            : stored;
    }

    public Task<SelfOrderRequest?> FindRequestAsync(string requestId, CancellationToken cancellationToken = default) =>
        store.FindRequestAsync(requestId, cancellationToken);

    public Task<IReadOnlyList<SelfOrderRequest>> RequestsAsync(int limit = 100, CancellationToken cancellationToken = default) =>
        store.RequestsAsync(limit, cancellationToken);

    public Task<IReadOnlyList<SelfOrderSession>> SessionsAsync(CancellationToken cancellationToken = default) =>
        store.SessionsAsync(cancellationToken);

    public async Task<SelfOrderRequest> AcceptAsync(string requestId, string actorId, string? workSessionId = null,
        CancellationToken cancellationToken = default)
    {
        var request = await store.FindRequestAsync(requestId, cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy yêu cầu tự gọi món.");
        if (request.Status is SelfOrderRequestStatus.Accepted or SelfOrderRequestStatus.SentToKitchen) return request;
        if (request.Status != SelfOrderRequestStatus.Pending) throw new InvalidOperationException("Yêu cầu không còn chờ xác nhận.");
        var now = _clock.GetUtcNow();
        var processing = request with { Status = SelfOrderRequestStatus.Processing, UpdatedAt = now, ActorId = RequireActor(actorId) };
        if (!await store.TryTransitionAsync(request.Id, SelfOrderRequestStatus.Pending, processing,
            Audit(request.Id, "Claim", actorId, "Nhận xử lý yêu cầu QR."), cancellationToken))
            throw new InvalidOperationException("Yêu cầu vừa được nhân viên khác xử lý.");
        try
        {
            var table = (await tables.TablesAsync()).Single(item => item.Id == request.TableId);
            var currentBooks = await pricing.PriceBooksAsync(cancellationToken);
            var currentCharges = await pricing.ServiceChargesAsync(cancellationToken);
            var incoming = Restore(request);
            incoming.ConfigurePricing(currentBooks, currentCharges, clock: _clock);
            var active = await openBills.ActiveAsync();
            var existing = active.FirstOrDefault(item => item.OrderCode == table.CurrentOrderCode);
            Cart target;
            string billId;
            if (existing is null)
            {
                target = incoming;
                target.SetSource(OrderSource.Qr);
                billId = "bill-" + request.Id;
            }
            else
            {
                target = existing.RestoreCart();
                target.ConfigurePricing(currentBooks, currentCharges, clock: _clock);
                foreach (var line in incoming.Lines)
                    target.AddConfigured(line.Product, line.SelectedOptions, line.Note, line.Quantity);
                billId = existing.Id;
            }
            var saved = await openBills.SaveAsync(OpenBill.Capture(billId, target, existing?.Revision ?? 0), actorId, workSessionId);
            await tables.SetTableStatusAsync(table.Id, DiningTableStatus.Occupied, saved.OrderCode);
            var session = (await store.SessionsAsync(cancellationToken)).Single(item => item.Id == request.SessionId);
            var finalStatus = SelfOrderRequestStatus.Accepted;
            if (session.RoutingMode == SelfOrderRoutingMode.AutoSendToKitchen)
            {
                await kitchen.SendChangesAsync(target, saved.OrderCode, actorId, workSessionId);
                finalStatus = SelfOrderRequestStatus.SentToKitchen;
            }
            var completed = processing with { Status = finalStatus, UpdatedAt = _clock.GetUtcNow(), OpenBillId = saved.Id };
            await store.TryTransitionAsync(request.Id, SelfOrderRequestStatus.Processing, completed,
                Audit(request.Id, finalStatus.ToString(), actorId, finalStatus == SelfOrderRequestStatus.SentToKitchen
                    ? "Đã xác nhận và gửi bar/bếp." : "Đã xác nhận vào bill bàn."), cancellationToken);
            RequestsChanged?.Invoke(this, EventArgs.Empty);
            return completed;
        }
        catch
        {
            await store.TryTransitionAsync(request.Id, SelfOrderRequestStatus.Processing,
                request with { UpdatedAt = _clock.GetUtcNow() }, Audit(request.Id, "Release", actorId, "Trả lại hàng chờ sau lỗi."), cancellationToken);
            throw;
        }
    }

    public async Task<SelfOrderRequest> RejectAsync(string requestId, string actorId, string reason,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Lý do từ chối là bắt buộc.");
        var request = await store.FindRequestAsync(requestId, cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy yêu cầu tự gọi món.");
        var rejected = request with { Status = SelfOrderRequestStatus.Rejected, ActorId = RequireActor(actorId),
            RejectionReason = reason.Trim(), UpdatedAt = _clock.GetUtcNow() };
        if (!await store.TryTransitionAsync(request.Id, SelfOrderRequestStatus.Pending, rejected,
            Audit(request.Id, "Reject", actorId, "Từ chối: " + reason.Trim()), cancellationToken))
            throw new InvalidOperationException("Chỉ yêu cầu đang chờ mới có thể từ chối.");
        RequestsChanged?.Invoke(this, EventArgs.Empty);
        return rejected;
    }

    public async Task<IReadOnlyList<SelfOrderMenuItem>> MenuItemsAsync(DiningTable table, CancellationToken cancellationToken = default)
    {
        var areaName = (await tables.AreasAsync()).FirstOrDefault(area => area.Id == table.AreaId)?.Name ?? "";
        var allGroups = await optionGroups.AllAsync();
        var allAssignments = await assignments.AllAsync();
        var priceBooks = await pricing.PriceBooksAsync(cancellationToken);
        var serviceCharges = await pricing.ServiceChargesAsync(cancellationToken);
        var result = new List<SelfOrderMenuItem>();
        foreach (var product in await products.SellableAsync())
        {
            var cart = new Cart();
            cart.SetVatRate(await settings.GetVatRateAsync());
            cart.ConfigurePricing(priceBooks, serviceCharges, clock: _clock);
            cart.AttachDiningTable(new(table.Id, table.Name, table.AreaId, areaName));
            cart.Add(product);
            var groups = allAssignments.Where(item => item.ProductId == product.Id).OrderBy(item => item.SortOrder)
                .Select(assignment => new { Assignment = assignment, Group = allGroups.SingleOrDefault(group => group.Id == assignment.OptionGroupId) })
                .Where(item => item.Group is not null && item.Group.IsAvailable && !item.Group.IsArchived)
                .Select(item =>
                {
                    var group = item.Group!;
                    var minimum = item.Assignment.IsRequired ? Math.Max(1, group.MinSelections) : 0;
                    return new SelfOrderOption(group.Id, group.Label, group.Mode, minimum, group.MaxSelections,
                        group.Values.Where(value => value.IsAvailable && !value.IsArchived).OrderBy(value => value.SortOrder)
                            .Select(value => new SelfOrderOptionValue(value.Id, value.Label, value.PriceAdjustment)).ToList());
                })
                .ToList();
            result.Add(new(product.Id, product.Name, product.Category, cart.Lines[0].UnitPrice, groups));
        }
        return result.OrderBy(item => item.Category).ThenBy(item => item.Name).ToList();
    }

    public Task<Cart> BuildStaffCartAsync(DiningTable table, IReadOnlyList<SelfOrderLineInput> lines, UserAccount actor,
        CancellationToken cancellationToken = default)
    {
        if (!actor.IsActive || !actor.RoleIsActive || !actor.Permissions.Contains(PosPermission.WaiterAccess)
            || !actor.Permissions.Contains(PosPermission.SalesAccess)) throw new UnauthorizedAccessException();
        return BuildCartAsync(table, lines, actor, cancellationToken);
    }

    private Task<Cart> BuildCartAsync(DiningTable table, IReadOnlyList<SelfOrderLineInput> lines, CancellationToken cancellationToken) =>
        BuildCartAsync(table, lines, QrActor, cancellationToken);

    private async Task<Cart> BuildCartAsync(DiningTable table, IReadOnlyList<SelfOrderLineInput> lines, UserAccount actor, CancellationToken cancellationToken)
    {
        var availableProducts = (await products.SellableAsync()).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var groups = (await optionGroups.AllAsync()).ToDictionary(item => item.Id, StringComparer.Ordinal);
        var productAssignments = (await assignments.AllAsync()).GroupBy(item => item.ProductId)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);
        var cart = new Cart();
        cart.SetVatRate(await settings.GetVatRateAsync());
        cart.ConfigurePricing(await pricing.PriceBooksAsync(cancellationToken), await pricing.ServiceChargesAsync(cancellationToken), clock: _clock);
        cart.AttachDiningTable(new(table.Id, table.Name, table.AreaId, ""));
        foreach (var input in lines)
        {
            if (input.Quantity is < 1 or > 99) throw new InvalidOperationException("Số lượng mỗi món phải từ 1 đến 99.");
            if (!availableProducts.TryGetValue(input.ProductId?.Trim() ?? "", out var product))
                throw new InvalidOperationException("Món không tồn tại hoặc đang ngừng bán.");
            var selectedIds = (input.OptionValueIds ?? []).Distinct(StringComparer.Ordinal).ToArray();
            var selected = new List<CartSelectedOption>();
            foreach (var assignment in productAssignments.GetValueOrDefault(product.Id) ?? [])
            {
                if (!groups.TryGetValue(assignment.OptionGroupId, out var group) || !group.IsAvailable || group.IsArchived) continue;
                var values = group.Values.Where(value => value.IsAvailable && !value.IsArchived && selectedIds.Contains(value.Id)).ToArray();
                var minimum = assignment.IsRequired ? Math.Max(1, group.MinSelections) : 0;
                if (values.Length < minimum || values.Length > group.MaxSelections || (group.Mode == OptionSelectionMode.Single && values.Length > 1))
                    throw new InvalidOperationException($"Lựa chọn cho {group.Label} không hợp lệ.");
                selected.AddRange(values.Select(value => new CartSelectedOption(group.Id, group.Label, value.Id, value.Label, value.PriceAdjustment)));
            }
            var allowedIds = productAssignments.GetValueOrDefault(product.Id)?.Select(item => item.OptionGroupId)
                .Where(groups.ContainsKey).SelectMany(id => groups[id].Values.Select(value => value.Id)).ToHashSet(StringComparer.Ordinal) ?? [];
            if (selectedIds.Any(id => !allowedIds.Contains(id))) throw new InvalidOperationException("Tùy chọn món đã bị thay đổi hoặc không hợp lệ.");
            cart.AddConfigured(product, selected, input.Note, input.Quantity);
        }
        if (promotions is not null)
            cart.ReplaceAdjustments(PriceAdjustmentSource.Promotion, await promotions.EvaluateAsync(cart, actor, _clock.GetUtcNow(), cancellationToken));
        return cart;
    }

    private async Task<SelfOrderSession> ValidSessionAsync(string token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token)) throw new InvalidOperationException("QR không hợp lệ.");
        var session = await store.FindSessionByTokenHashAsync(HashToken(token.Trim()), cancellationToken);
        if (session is null || !session.IsValidAt(_clock.GetUtcNow()))
            throw new InvalidOperationException("QR đã hết hạn, bị thay thế hoặc không hợp lệ. Vui lòng liên hệ nhân viên.");
        return session;
    }

    private static Cart Restore(SelfOrderRequest request)
    {
        var snapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(request.CartJson)
            ?? throw new InvalidOperationException("Snapshot yêu cầu QR không hợp lệ.");
        var cart = new Cart();
        cart.RestoreOpenBill(snapshot, request.OrderCode);
        return cart;
    }

    private static string Fingerprint(Cart cart)
    {
        var payload = cart.Lines.Select(line => new
        {
            line.Product.Id,
            line.Quantity,
            line.Note,
            Options = line.SelectedOptions.Select(option => new { option.GroupId, option.ValueId }).OrderBy(option => option.GroupId).ThenBy(option => option.ValueId)
        });
        return HashToken(JsonSerializer.Serialize(payload));
    }

    public static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private async Task RequireNewSaleAsync(CancellationToken cancellationToken)
    {
        if (distribution is null) return;
        try
        {
            var licence = (await distribution.GetStatusAsync(cancellationToken)).License;
            if (licence.CanStartSale && SubscriptionAccess.AllowsExistingOrSubscription(licence, SubscriptionModules.SelfOrder)) return;
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        throw new InvalidOperationException("Bản quyền hoặc thời gian dùng thử đã hết; không thể bắt đầu đơn mới.");
    }

    private static string RequireActor(string actorId) => string.IsNullOrWhiteSpace(actorId)
        ? throw new InvalidOperationException("Thiếu nhân viên xử lý.") : actorId.Trim();
    private SelfOrderAudit Audit(string requestId, string action, string actorId, string details) =>
        new("audit-" + Guid.NewGuid().ToString("N"), requestId, action, RequireActor(actorId), _clock.GetUtcNow(), details);
}
