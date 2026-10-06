using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

public sealed record WaiterPairingCode(string Id, string CodeHash, string IssuedBy, DateTimeOffset IssuedAt,
    DateTimeOffset? UsedAt = null);
public sealed record WaiterPairingIssue(string Code);
public sealed record WaiterDevice(string Id, string Name, string UserId, string UserDisplayName, string TokenHash,
    DateTimeOffset PairedAt, DateTimeOffset LastSeenAt, DateTimeOffset? RevokedAt = null)
{
    public bool IsActive => RevokedAt is null;
}
public sealed record WaiterSessionIssue(string Token, WaiterDevice Device);
public sealed record WaiterAudit(string Id, string DeviceId, string ActorId, string Action, DateTimeOffset OccurredAt,
    string? BillId = null, int? Revision = null, string SafeDetails = "");
public sealed record WaiterTable(string Id, string Name, string AreaName, DiningTableStatus Status, string? BillId,
    string? OrderCode, int? Revision, IReadOnlyList<SelfOrderLineInput> Lines, int ItemCount, decimal Total);
public sealed record WaiterOverview(string EmployeeName,
    IReadOnlyList<WaiterTable> Tables, IReadOnlyList<SelfOrderMenuItem> Menu);
public sealed record WaiterBillSubmission(string IdempotencyKey, string TableId, string? BillId, int ExpectedRevision,
    IReadOnlyList<SelfOrderLineInput> Lines, bool SendToKitchen = false);
public sealed record WaiterBillResult(string BillId, string OrderCode, int Revision, decimal Total, bool SentToKitchen);
public sealed class WaiterForbiddenException() : UnauthorizedAccessException("Tài khoản không còn quyền dùng thiết bị phục vụ.");

public interface IWaiterDeviceStore
{
    Task SavePairingAsync(WaiterPairingCode pairing, CancellationToken cancellationToken = default);
    Task<WaiterDevice> PairAsync(string codeHash, WaiterDevice device, WaiterAudit audit, DateTimeOffset now,
        CancellationToken cancellationToken = default);
    Task<WaiterPairingCode?> FindPairingByCodeHashAsync(string codeHash, CancellationToken cancellationToken = default);
    Task<WaiterDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WaiterDevice>> DevicesAsync(CancellationToken cancellationToken = default);
    Task RevokeAsync(string deviceId, WaiterAudit audit, CancellationToken cancellationToken = default);
    Task TouchAsync(string deviceId, DateTimeOffset now, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WaiterAudit>> AuditAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<WaiterBillResult?> FindBillResultAsync(string deviceId, string idempotencyKey, string fingerprint,
        CancellationToken cancellationToken = default);
    Task<WaiterBillResult> SaveBillIdempotentlyAsync(OpenBill bill, WaiterDevice device, string workSessionId,
        string idempotencyKey, string fingerprint, bool sendToKitchen, CancellationToken cancellationToken = default);
    Task<WaiterBillResult> MarkKitchenSentAsync(string deviceId, string idempotencyKey, WaiterAudit audit,
        CancellationToken cancellationToken = default);
    Task AppendAuditAsync(WaiterAudit audit, CancellationToken cancellationToken = default);
}

public sealed class WaiterOrderingService(
    IWaiterDeviceStore devices,
    IUserStore users,
    IWorkSessionStore workSessions,
    IPasswordHasher passwords,
    IDiningTableStore tables,
    IOpenBillStore bills,
    IOrderStore orders,
    SelfOrderService cartBuilder,
    KitchenTicketDispatchService kitchen,
    ILoginThrottle? loginThrottle = null,
    TimeProvider? clock = null,
    IDistributionService? distribution = null) : IWaiterWorkflow
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ILoginThrottle _loginThrottle = loginThrottle ?? new LocalLoginThrottle();
    public event EventHandler? BillsChanged;

    public async Task<WaiterPairingIssue> IssuePairingAsync(UserAccount actor,
        CancellationToken cancellationToken = default)
    {
        Require(actor, PosPermission.SettingsManage);
        var now = _clock.GetUtcNow();
        var code = RandomNumberGenerator.GetInt32(10000000, 100000000).ToString();
        await devices.SavePairingAsync(new("pair-" + Guid.NewGuid().ToString("N"), Hash(code), actor.Id, now), cancellationToken);
        return new(code);
    }

    public async Task<WaiterSessionIssue> PairAsync(string code, string username, string password, string deviceName,
        CancellationToken cancellationToken = default)
    {
        var normalized = string.IsNullOrWhiteSpace(username) ? "" : AccessPolicy.NormalizeUsername(username);
        var throttleKey = "waiter:" + normalized;
        if (_loginThrottle.GetState(throttleKey).IsLocked) throw Denied();
        var user = await users.FindByUsernameAsync(normalized);
        if (user is null || !CanUseWaiter(user) || !passwords.Verify(password ?? "", user.PasswordHash))
        {
            _loginThrottle.RecordFailure(throttleKey);
            throw Denied();
        }
        var issued = await PairForUserAsync(code, user, deviceName, cancellationToken);
        _loginThrottle.Reset(throttleKey);
        return issued;
    }

    public async Task<WaiterSessionIssue> PairWithQrAsync(string code, string deviceName,
        CancellationToken cancellationToken = default)
    {
        var pairing = await devices.FindPairingByCodeHashAsync(Hash(code?.Trim() ?? ""), cancellationToken);
        if (pairing is null || pairing.UsedAt is not null) throw Denied();
        var user = await users.FindByIdAsync(pairing.IssuedBy);
        if (user is null || !CanUseWaiter(user)) throw Denied();
        return await PairForUserAsync(code ?? "", user, deviceName, cancellationToken);
    }

    private async Task<WaiterSessionIssue> PairForUserAsync(string code, UserAccount user, string deviceName,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(deviceName) || deviceName.Trim().Length is < 2 or > 80) throw Denied();
        var now = _clock.GetUtcNow();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var device = new WaiterDevice("waiter-" + Guid.NewGuid().ToString("N"), deviceName.Trim(), user.Id,
            user.DisplayName, Hash(token), now, now);
        var audit = Audit(device, user.Id, "Pair", "Thiết bị được ghép nối bằng QR.");
        var paired = await devices.PairAsync(Hash(code.Trim()), device, audit, now, cancellationToken);
        return new(token, paired);
    }

    public async Task<WaiterOverview> OverviewAsync(string token, string? tableId = null,
        CancellationToken cancellationToken = default)
    {
        var (device, user) = await AuthenticateAsync(token, cancellationToken);
        var allTables = (await tables.TablesAsync()).Where(x => !x.IsArchived && x.Status != DiningTableStatus.Disabled).ToList();
        var active = await bills.ActiveAsync();
        var areas = (await tables.AreasAsync()).ToDictionary(x => x.Id, x => x.Name, StringComparer.Ordinal);
        var tableRows = allTables.Select(table =>
        {
            var bill = active.FirstOrDefault(x => x.OrderCode == table.CurrentOrderCode);
            var cart = bill?.RestoreCart();
            var lines = cart?.Lines.Select(line => new SelfOrderLineInput(line.Product.Id, line.Quantity,
                line.SelectedOptions.Select(option => option.ValueId).ToList(), line.Note)).ToList() ?? [];
            return new WaiterTable(table.Id, table.Name, areas.GetValueOrDefault(table.AreaId) ?? "", table.Status,
                bill?.Id, bill?.OrderCode, bill?.Revision, lines, cart?.ItemCount ?? 0, cart?.Total ?? 0m);
        }).ToList();
        var selected = allTables.FirstOrDefault(x => x.Id == tableId) ?? allTables.FirstOrDefault();
        var menu = selected is null ? [] : await cartBuilder.MenuItemsAsync(selected, cancellationToken);
        return new(user.DisplayName, tableRows, menu);
    }

    public async Task<WaiterBillResult> SaveBillAsync(string token, WaiterBillSubmission submission,
        CancellationToken cancellationToken = default)
    {
        var (device, user) = await AuthenticateAsync(token, cancellationToken);
        if (string.IsNullOrWhiteSpace(submission.IdempotencyKey) || submission.IdempotencyKey.Trim().Length > 100)
            throw new InvalidOperationException("Thiếu mã chống gửi trùng.");
        if (submission.Lines is null || submission.Lines.Count == 0 || submission.Lines.Count > 30)
            throw new InvalidOperationException("Bill phải có từ 1 đến 30 dòng món.");
        var fingerprint = Hash(JsonSerializer.Serialize(submission with { IdempotencyKey = "" }));
        var replay = await devices.FindBillResultAsync(device.Id, submission.IdempotencyKey.Trim(), fingerprint, cancellationToken);
        if (replay is not null)
        {
            if (submission.SendToKitchen && !replay.SentToKitchen)
            {
                var replayBill = await bills.FindAsync(replay.BillId) ?? throw Conflict();
                var replaySession = await workSessions.FindOpenForUserAsync(user.Id);
                await kitchen.SendChangesAsync(replayBill.RestoreCart(), replayBill.OrderCode, user.Id, replaySession?.Id);
                replay = await devices.MarkKitchenSentAsync(device.Id, submission.IdempotencyKey.Trim(),
                    Audit(device, user.Id, "KitchenSend", "Đã gửi thay đổi đến bar/bếp.", replayBill), cancellationToken);
            }
            return replay;
        }
        var table = (await tables.TablesAsync()).SingleOrDefault(x => x.Id == submission.TableId && !x.IsArchived
            && x.Status != DiningTableStatus.Disabled) ?? throw new InvalidOperationException("Bàn không còn phục vụ.");
        OpenBill? existing = null;
        if (!string.IsNullOrWhiteSpace(submission.BillId))
        {
            existing = await bills.FindAsync(submission.BillId) ?? throw Conflict();
            if (existing.State != OpenBillState.Open || existing.Revision != submission.ExpectedRevision
                || existing.RestoreCart().DiningTable?.TableId != table.Id) throw Conflict();
        }
        else if (submission.ExpectedRevision != 0 || !string.IsNullOrWhiteSpace(table.CurrentOrderCode)) throw Conflict();
        if (existing is null) await RequireNewSaleAsync(cancellationToken);
        else await RequireSubscriptionEditAsync(cancellationToken);

        var cart = await cartBuilder.BuildStaffCartAsync(table, submission.Lines, user, cancellationToken);
        var orderCode = existing?.OrderCode ?? await orders.NextCodeAsync();
        cart.AssignOrderCode(orderCode);
        if (existing is not null)
        {
            var old = existing.RestoreCart();
            var replacementLines = cart.Lines.ToArray();
            var replacementAdjustments = cart.Adjustments.ToArray();
            cart.RestoreOpenBill(new OpenBillCartSnapshot(replacementLines, replacementAdjustments, cart.VatRate,
                old.CustomerSnapshot, cart.DiningTable, old.Reservation), orderCode);
        }
        var bill = OpenBill.Capture(existing?.Id ?? "bill-" + Guid.NewGuid().ToString("N"), cart, existing?.Revision ?? 0);
        var workSession = await workSessions.FindOpenForUserAsync(user.Id);
        var result = await devices.SaveBillIdempotentlyAsync(bill, device, workSession?.Id ?? "waiter-session",
            submission.IdempotencyKey.Trim(), fingerprint, submission.SendToKitchen, cancellationToken);
        if (submission.SendToKitchen)
        {
            var saved = await bills.FindAsync(result.BillId) ?? throw Conflict();
            await kitchen.SendChangesAsync(saved.RestoreCart(), saved.OrderCode, user.Id, workSession?.Id);
            result = await devices.MarkKitchenSentAsync(device.Id, submission.IdempotencyKey.Trim(),
                Audit(device, user.Id, "KitchenSend", "Đã gửi thay đổi đến bar/bếp.", saved), cancellationToken);
        }
        BillsChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public async Task RevokeAsync(UserAccount actor, string deviceId, CancellationToken cancellationToken = default)
    {
        Require(actor, PosPermission.SettingsManage);
        var device = (await devices.DevicesAsync(cancellationToken)).SingleOrDefault(x => x.Id == deviceId)
            ?? throw new InvalidOperationException("Không tìm thấy thiết bị.");
        await devices.RevokeAsync(deviceId, Audit(device, actor.Id, "Revoke", "Thiết bị đã bị thu hồi."), cancellationToken);
    }

    public Task<IReadOnlyList<WaiterDevice>> DevicesAsync(UserAccount actor, CancellationToken cancellationToken = default)
    {
        Require(actor, PosPermission.SettingsManage);
        return devices.DevicesAsync(cancellationToken);
    }

    public Task<IReadOnlyList<WaiterAudit>> AuditAsync(UserAccount actor, int limit = 100, CancellationToken cancellationToken = default)
    {
        Require(actor, PosPermission.SettingsManage);
        return devices.AuditAsync(limit, cancellationToken);
    }

    private async Task<(WaiterDevice Device, UserAccount User)> AuthenticateAsync(string token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) throw Denied();
        var device = await devices.FindByTokenHashAsync(Hash(token.Trim()), ct);
        if (device is null || !device.IsActive) throw Denied();
        var user = await users.FindByIdAsync(device.UserId);
        if (user is null || !user.IsActive || !user.RoleIsActive || !user.Permissions.Contains(PosPermission.WaiterAccess)
            || !user.Permissions.Contains(PosPermission.SalesAccess)) throw new WaiterForbiddenException();
        await devices.TouchAsync(device.Id, _clock.GetUtcNow(), ct);
        return (device, user);
    }

    private WaiterAudit Audit(WaiterDevice device, string actor, string action, string details, OpenBill? bill = null) =>
        new("waiter-audit-" + Guid.NewGuid().ToString("N"), device.Id, actor, action, _clock.GetUtcNow(), bill?.Id, bill?.Revision, details);
    private static void Require(UserAccount user, PosPermission permission)
    {
        if (!user.IsActive || !user.RoleIsActive || !user.Permissions.Contains(permission)) throw new UnauthorizedAccessException();
    }

    private static bool CanUseWaiter(UserAccount user) => user.IsActive && user.RoleIsActive
        && user.Permissions.Contains(PosPermission.WaiterAccess) && user.Permissions.Contains(PosPermission.SalesAccess);
    private async Task RequireSubscriptionEditAsync(CancellationToken cancellationToken)
    {
        if (distribution is null) return;
        var licence = (await distribution.GetStatusAsync(cancellationToken)).License;
        if (SubscriptionAccess.RequiresModuleGate(licence)
            && !SubscriptionAccess.Allows(licence, SubscriptionModules.WaiterLan))
            throw new InvalidOperationException("Gói thuê bao không cho phép sửa đơn từ thiết bị phục vụ.");
    }

    private async Task RequireNewSaleAsync(CancellationToken cancellationToken)
    {
        if (distribution is null) return;
        try
        {
            var licence = (await distribution.GetStatusAsync(cancellationToken)).License;
            if (licence.CanStartSale && SubscriptionAccess.AllowsExistingOrSubscription(licence, SubscriptionModules.WaiterLan)) return;
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        throw new InvalidOperationException("Bản quyền hoặc thời gian dùng thử đã hết; không thể bắt đầu bill mới.");
    }

    private static UnauthorizedAccessException Denied() => new("Thông tin đăng nhập hoặc mã ghép nối không hợp lệ.");
    private static InvalidOperationException Conflict() => new("Bill đã thay đổi hoặc bị khóa thanh toán. Hãy tải lại.");
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
