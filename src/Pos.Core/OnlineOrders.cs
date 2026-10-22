using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

public enum OrderSource { Counter, Table, Qr, Delivery, Manual }
public enum OnlineOrderStatus { NeedsAttention, Received, Preparing, Completed, Cancelled }
public enum OnlinePaymentStatus { Unpaid, ProviderPaid, CollectOnDelivery }
public enum CatalogMappingKind { Product, OptionValue }

public sealed record ExternalCatalogMapping(string Id, string ChannelCode, CatalogMappingKind Kind,
    string ExternalKey, string InternalId, string ExternalLabel = "", bool IsActive = true,
    DateTimeOffset UpdatedAt = default);
public sealed record OnlineOrderOptionInput(string ExternalKey, string Label = "");
public sealed record OnlineOrderLineInput(string ExternalProductKey, int Quantity,
    IReadOnlyList<OnlineOrderOptionInput>? Options = null, string Note = "")
{
    public IReadOnlyList<OnlineOrderOptionInput> Options { get; init; } = Options ?? [];
}
public sealed record OnlinePaymentSnapshot(OnlinePaymentStatus Status, decimal Amount, string Provider,
    string Reference, string Currency = "VND");
public sealed record OnlineOrderSubmission(string ChannelCode, string ExternalOrderId,
    IReadOnlyList<OnlineOrderLineInput> Lines, OnlinePaymentSnapshot Payment, string CustomerName = "",
    string DeliveryAddress = "", string Note = "");
public sealed record OnlineOrderIssue(string Code, string Message, string ExternalKey = "");
public sealed record OnlineOrder(
    string Id, string ChannelCode, string ExternalOrderId, string Fingerprint, string OrderCode,
    OnlineOrderStatus Status, string SubmissionJson, string CartJson, decimal PosTotal,
    OnlinePaymentSnapshot Payment, IReadOnlyList<OnlineOrderIssue> Issues, int Version,
    DateTimeOffset ReceivedAt, DateTimeOffset UpdatedAt, string ActorId = "", string CancelReason = "")
{
    public bool RequiresAttention => Status == OnlineOrderStatus.NeedsAttention;
}
public sealed record OnlineOrderAudit(string Id, string OnlineOrderId, string Action, string ActorId,
    DateTimeOffset OccurredAt, string SafeDetails);

public interface IOnlineOrderStore
{
    Task SaveMappingAsync(ExternalCatalogMapping mapping, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ExternalCatalogMapping>> MappingsAsync(string? channelCode = null, CancellationToken cancellationToken = default);
    Task<OnlineOrder> InsertIdempotentlyAsync(OnlineOrder order, CancellationToken cancellationToken = default);
    Task<OnlineOrder?> FindAsync(string id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OnlineOrder>> OrdersAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<bool> TryUpdateAsync(OnlineOrder order, int expectedVersion, OnlineOrderAudit audit, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OnlineOrderAudit>> AuditAsync(string orderId, CancellationToken cancellationToken = default);
}

public sealed class OnlineOrderService(
    IOnlineOrderStore store, IProductStore products, IOptionGroupStore optionGroups,
    IProductOptionAssignmentStore assignments, ISettingsStore settings, IPricingStore pricing,
    IInventoryStore inventory, IOrderStore orders, KitchenTicketDispatchService kitchen,
    TimeProvider? timeProvider = null, IDistributionService? distribution = null) : IOnlineOrderWorkflow
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;

    private async Task RequireSalesEntitlementAsync(CancellationToken cancellationToken)
    {
        if (distribution is null) return;
        var licence = (await distribution.GetStatusAsync(cancellationToken)).License;
        if (!SubscriptionAccess.AllowsExistingOrSubscription(licence, LicenseModules.Sales))
            throw new UnauthorizedAccessException("Gói thuê bao không cho phép nhận hoặc hoàn tất đơn online.");
    }

    public async Task SaveMappingAsync(ExternalCatalogMapping mapping, UserAccount actor, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var normalized = mapping with
        {
            Id = string.IsNullOrWhiteSpace(mapping.Id) ? "map-" + Guid.NewGuid().ToString("N") : RequireKey(mapping.Id, "ID mapping"),
            ChannelCode = RequireCode(mapping.ChannelCode, "Mã kênh"),
            ExternalKey = RequireKey(mapping.ExternalKey, "Mã ngoài"),
            InternalId = RequireKey(mapping.InternalId, "Mã nội bộ"),
            ExternalLabel = Bound(mapping.ExternalLabel, 120, "Tên ngoài"), UpdatedAt = _clock.GetUtcNow()
        };
        var validInternal = normalized.Kind == CatalogMappingKind.Product
            ? (await products.AllAsync()).Any(x => x.Id == normalized.InternalId)
            : (await optionGroups.AllAsync()).SelectMany(x => x.Values).Any(x => x.Id == normalized.InternalId);
        if (!validInternal) throw new InvalidOperationException("Không tìm thấy catalog nội bộ cho mapping.");
        await store.SaveMappingAsync(normalized, cancellationToken);
    }

    public async Task<OnlineOrder> ImportAsync(OnlineOrderSubmission submission, CancellationToken cancellationToken = default)
    {
        await RequireSalesEntitlementAsync(cancellationToken);
        var channel = RequireCode(submission.ChannelCode, "Mã kênh");
        var externalId = RequireKey(submission.ExternalOrderId, "Mã đơn ngoài");
        if (submission.Lines is null || submission.Lines.Count is < 1 or > 50 || submission.Lines.Any(x => x.Quantity is < 1 or > 99))
            throw new InvalidOperationException("Đơn online phải có 1–50 dòng và số lượng mỗi dòng từ 1–99.");
        if (submission.Payment.Amount < 0m || decimal.Truncate(submission.Payment.Amount) != submission.Payment.Amount)
            throw new InvalidOperationException("Thanh toán online phải là số nguyên VND không âm.");
        var normalizedLines = submission.Lines.Select(line => line with
        {
            ExternalProductKey = RequireKey(line.ExternalProductKey, "Mã món ngoài"),
            Note = Bound(line.Note, 300, "Ghi chú món"),
            Options = line.Options.Select(option => option with
            {
                ExternalKey = RequireKey(option.ExternalKey, "Mã tùy chọn ngoài"),
                Label = Bound(option.Label, 120, "Tên tùy chọn ngoài")
            }).ToList()
        }).ToList();
        var normalized = submission with
        {
            ChannelCode = channel,
            ExternalOrderId = externalId,
            Lines = normalizedLines,
            CustomerName = Bound(submission.CustomerName, 120, "Tên khách"),
            DeliveryAddress = Bound(submission.DeliveryAddress, 300, "Địa chỉ giao hàng"),
            Note = Bound(submission.Note, 500, "Ghi chú đơn"),
            Payment = submission.Payment with
            {
                Provider = Bound(submission.Payment.Provider, 100, "Provider"),
                Reference = Bound(submission.Payment.Reference, 120, "Tham chiếu provider"),
                Currency = Bound(submission.Payment.Currency, 10, "Tiền tệ").ToUpperInvariant()
            }
        };
        var now = _clock.GetUtcNow();
        var evaluated = await EvaluateAsync(normalized, cancellationToken);
        var fingerprint = Fingerprint(normalized);
        var row = new OnlineOrder("online-" + Guid.NewGuid().ToString("N"), channel, externalId, fingerprint,
            "ONL-" + externalId, evaluated.Issues.Count == 0 ? OnlineOrderStatus.Received : OnlineOrderStatus.NeedsAttention,
            JsonSerializer.Serialize(normalized), evaluated.CartJson, evaluated.Total, normalized.Payment,
            evaluated.Issues, 1, now, now);
        return await store.InsertIdempotentlyAsync(row, cancellationToken);
    }

    public async Task<OnlineOrder> ReprocessAsync(string id, UserAccount actor, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var current = await RequiredAsync(id, cancellationToken);
        if (current.Status != OnlineOrderStatus.NeedsAttention) return current;
        var submission = JsonSerializer.Deserialize<OnlineOrderSubmission>(current.SubmissionJson)
            ?? throw new InvalidOperationException("Payload đơn online không hợp lệ.");
        var evaluated = await EvaluateAsync(submission, cancellationToken);
        var updated = current with { Status = evaluated.Issues.Count == 0 ? OnlineOrderStatus.Received : OnlineOrderStatus.NeedsAttention,
            CartJson = evaluated.CartJson, PosTotal = evaluated.Total, Issues = evaluated.Issues,
            Version = current.Version + 1, UpdatedAt = _clock.GetUtcNow(), ActorId = actor.Id };
        return await UpdateAsync(current, updated, "Reprocess", actor, evaluated.Issues.Count == 0 ? "Mapping hợp lệ; đơn đã sẵn sàng." : "Đơn vẫn cần xử lý mapping.", cancellationToken);
    }

    public async Task<OnlineOrder> StartPreparingAsync(string id, UserAccount actor, string? workSessionId,
        CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var current = await RequiredAsync(id, cancellationToken);
        if (current.Status == OnlineOrderStatus.Preparing) return current;
        if (current.Status != OnlineOrderStatus.Received) throw new InvalidOperationException("Chỉ đơn đã nhận mới được gửi chế biến.");
        var cart = Restore(current);
        await kitchen.SendChangesAsync(cart, current.OrderCode, actor.Id, workSessionId);
        var updated = current with { Status = OnlineOrderStatus.Preparing, Version = current.Version + 1,
            UpdatedAt = _clock.GetUtcNow(), ActorId = actor.Id };
        return await UpdateAsync(current, updated, "Preparing", actor, "Đã gửi snapshot hợp lệ đến bar/bếp.", cancellationToken);
    }

    public async Task<OnlineOrder> CompleteAsync(string id, UserAccount actor, WorkSession workSession,
        CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var current = await RequiredAsync(id, cancellationToken);
        if (current.Status == OnlineOrderStatus.Completed) return current;
        if (current.Status != OnlineOrderStatus.Preparing) throw new InvalidOperationException("Đơn phải đang chế biến trước khi hoàn tất.");
        await RequireSalesEntitlementAsync(cancellationToken);
        if (current.Payment.Status != OnlinePaymentStatus.ProviderPaid)
            throw new InvalidOperationException("Đơn chưa có thanh toán online đã xác minh; không được trộn với thanh toán tại quầy.");
        var cart = Restore(current);
        if (current.Payment.Amount != cart.Total || !string.Equals(current.Payment.Currency, "VND", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Thanh toán online không khớp tổng VND do POS tính.");
        var now = _clock.GetUtcNow();
        var paymentLine = new PaymentLine("online-pay-" + current.Id, PaymentMethod.ExternalOnline, cart.Total, 0m, 0m,
            PaymentLineStatus.Succeeded, PaymentConfirmationSource.Provider, now, "external-provider",
            current.Payment.Provider, current.Payment.Reference);
        var session = new PaymentSession("online-session-" + current.Id, current.OrderCode, cart.Total,
            PaymentSessionStatus.Paid, [paymentLine], current.ReceivedAt, now, actor.Id, actor.DisplayName,
            workSession.Id, SnapshotKey: cart.PaymentSnapshotKey());
        var order = Order.FromPaymentSession(cart, current.OrderCode, now, session, current.CustomerName(), current.Note(), actor, workSession) with
        {
            SalesChannel = SalesChannel.Delivery,
            Source = OrderSource.Delivery,
            OnlineChannelCode = current.ChannelCode,
            ExternalOrderId = current.ExternalOrderId
        };
        await orders.SavePaidAsync(order, session);
        var updated = current with { Status = OnlineOrderStatus.Completed, Version = current.Version + 1,
            UpdatedAt = now, ActorId = actor.Id };
        return await UpdateAsync(current, updated, "Completed", actor, "Đã hoàn tất bằng payment online tách biệt.", cancellationToken);
    }

    public async Task<OnlineOrder> CancelAsync(string id, UserAccount actor, string reason, CancellationToken cancellationToken = default)
    {
        RequireManage(actor);
        var current = await RequiredAsync(id, cancellationToken);
        if (current.Status == OnlineOrderStatus.Completed) throw new InvalidOperationException("Không hủy trực tiếp đơn đã hoàn tất; dùng quy trình hoàn tiền.");
        if (current.Status == OnlineOrderStatus.Cancelled) return current;
        var clean = reason.Trim();
        if (clean.Length is < 3 or > 300) throw new InvalidOperationException("Lý do hủy phải có 3–300 ký tự.");
        var updated = current with { Status = OnlineOrderStatus.Cancelled, CancelReason = clean,
            Version = current.Version + 1, UpdatedAt = _clock.GetUtcNow(), ActorId = actor.Id };
        return await UpdateAsync(current, updated, "Cancelled", actor, "Đã hủy có lý do.", cancellationToken);
    }

    private async Task<(string CartJson, decimal Total, IReadOnlyList<OnlineOrderIssue> Issues)> EvaluateAsync(
        OnlineOrderSubmission submission, CancellationToken cancellationToken)
    {
        var allProducts = await products.AllAsync();
        var groups = await optionGroups.AllAsync();
        var assigned = await assignments.AllAsync();
        var maps = (await store.MappingsAsync(submission.ChannelCode, cancellationToken)).Where(x => x.IsActive).ToList();
        var issues = new List<OnlineOrderIssue>();
        var cart = new Cart();
        cart.SetVatRate(await settings.GetVatRateAsync());
        cart.ConfigurePricing(await pricing.PriceBooksAsync(cancellationToken), await pricing.ServiceChargesAsync(cancellationToken));
        cart.SetSalesChannel(SalesChannel.Delivery);
        cart.SetSource(OrderSource.Delivery);
        foreach (var input in submission.Lines)
        {
            var productMap = maps.SingleOrDefault(x => x.Kind == CatalogMappingKind.Product && x.ExternalKey == input.ExternalProductKey.Trim());
            var product = productMap is null ? null : allProducts.SingleOrDefault(x => x.Id == productMap.InternalId);
            if (product is null) { issues.Add(new("PRODUCT_MAPPING_MISSING", "Chưa mapping món từ kênh ngoài.", input.ExternalProductKey)); continue; }
            if (!product.IsAvailable || product.IsArchived) { issues.Add(new("PRODUCT_UNAVAILABLE", "Món đã ngừng bán hoặc tạm hết.", input.ExternalProductKey)); continue; }
            var selected = new List<CartSelectedOption>();
            var lineHasIssue = false;
            foreach (var optionInput in input.Options)
            {
                var optionMap = maps.SingleOrDefault(x => x.Kind == CatalogMappingKind.OptionValue && x.ExternalKey == optionInput.ExternalKey.Trim());
                var group = optionMap is null ? null : groups.FirstOrDefault(x => x.Values.Any(v => v.Id == optionMap.InternalId));
                var value = group?.Values.SingleOrDefault(x => x.Id == optionMap!.InternalId);
                if (group is null || value is null || !value.IsAvailable || value.IsArchived
                    || !assigned.Any(x => x.ProductId == product.Id && x.OptionGroupId == group.Id))
                { issues.Add(new("OPTION_MAPPING_INVALID", "Tùy chọn chưa mapping, ngừng bán hoặc không thuộc món.", optionInput.ExternalKey)); lineHasIssue = true; continue; }
                selected.Add(new(group.Id, group.Label, value.Id, value.Label, value.PriceAdjustment));
            }
            if (lineHasIssue) continue;
            cart.AddConfigured(product, selected, input.Note.Trim(), input.Quantity);
        }
        if (issues.Count == 0)
        {
            var validation = cart.ValidateAgainstCatalog(allProducts, groups, assigned);
            if (!validation.Success)
                issues.Add(new("CATALOG_INVALID", validation.Error ?? "Cấu hình món hoặc tùy chọn không hợp lệ.", submission.ExternalOrderId));
        }
        if (issues.Count == 0)
        {
            var toggles = await settings.GetFeatureToggleSettingsAsync();
            if (toggles.InventoryEnabled && toggles.RecipeEnabled)
            {
                var availability = await inventory.AvailabilityAsync(cart.Lines.Select(x => x.Product).DistinctBy(x => x.Id).ToList(), cancellationToken);
                foreach (var line in cart.Lines)
                {
                    var state = availability.FirstOrDefault(x => x.ProductId == line.Product.Id);
                    if (state?.State == ProductStockState.OutOfStock)
                        issues.Add(new("OUT_OF_STOCK", state.Message, line.Product.Id));
                }
            }
            if (submission.Payment.Status == OnlinePaymentStatus.ProviderPaid
                && (submission.Payment.Amount != cart.Total || !string.Equals(submission.Payment.Currency, "VND", StringComparison.OrdinalIgnoreCase)
                    || string.IsNullOrWhiteSpace(submission.Payment.Provider) || string.IsNullOrWhiteSpace(submission.Payment.Reference)))
                issues.Add(new("PAYMENT_MISMATCH", "Thanh toán provider không khớp tổng VND hoặc thiếu tham chiếu.", submission.ExternalOrderId));
        }
        var json = cart.IsEmpty ? "" : JsonSerializer.Serialize(new OpenBillCartSnapshot(cart.Lines, cart.Adjustments,
            cart.VatRate, null, null, Source: OrderSource.Delivery));
        return (json, cart.Total, issues);
    }

    private static Cart Restore(OnlineOrder order)
    {
        if (string.IsNullOrWhiteSpace(order.CartJson)) throw new InvalidOperationException("Đơn chưa có snapshot catalog hợp lệ.");
        var snapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(order.CartJson)
            ?? throw new InvalidOperationException("Snapshot đơn online không hợp lệ.");
        var cart = new Cart();
        cart.RestoreOpenBill(snapshot, order.OrderCode);
        cart.SetSalesChannel(SalesChannel.Delivery);
        cart.SetSource(OrderSource.Delivery);
        return cart;
    }

    private async Task<OnlineOrder> RequiredAsync(string id, CancellationToken token) =>
        await store.FindAsync(id, token) ?? throw new InvalidOperationException("Không tìm thấy đơn online.");
    private async Task<OnlineOrder> UpdateAsync(OnlineOrder before, OnlineOrder after, string action, UserAccount actor, string details, CancellationToken token)
    {
        var audit = new OnlineOrderAudit("online-audit-" + Guid.NewGuid().ToString("N"), before.Id, action, actor.Id, _clock.GetUtcNow(), details);
        if (!await store.TryUpdateAsync(after, before.Version, audit, token))
            throw new InvalidOperationException("Đơn vừa được cập nhật ở nơi khác; vui lòng tải lại.");
        return after;
    }
    private static string RequireCode(string value, string field) { var clean = value.Trim().ToUpperInvariant(); if (clean.Length is < 2 or > 40 || clean.Any(x => !(char.IsAsciiLetterOrDigit(x) || x is '-' or '_'))) throw new InvalidOperationException($"{field} phải có 2–40 ký tự chữ, số, - hoặc _."); return clean; }
    private static string RequireKey(string value, string field) { var clean = value.Trim(); if (clean.Length is < 1 or > 100) throw new InvalidOperationException($"{field} phải có 1–100 ký tự."); return clean; }
    private static string Bound(string value, int maxLength, string field) { var clean = (value ?? "").Trim(); if (clean.Length > maxLength) throw new InvalidOperationException($"{field} tối đa {maxLength} ký tự."); return clean; }
    private static string Fingerprint(OnlineOrderSubmission value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value))));
    private static void RequireManage(UserAccount actor) { if (!actor.Permissions.Contains(PosPermission.OnlineOrdersManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý đơn online."); }
}

internal static class OnlineOrderExtensions
{
    public static OnlineOrderSubmission Submission(this OnlineOrder order) => JsonSerializer.Deserialize<OnlineOrderSubmission>(order.SubmissionJson)!;
    public static string CustomerName(this OnlineOrder order) => order.Submission().CustomerName;
    public static string Note(this OnlineOrder order) => order.Submission().Note;
}
