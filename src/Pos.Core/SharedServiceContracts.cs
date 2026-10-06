namespace Pos.Core;

// Role-neutral contracts for services that pages previously consumed as concrete classes. The Server
// registers the existing implementation; a LAN Client registers a remote proxy of the same contract,
// so the page and its components are identical on both roles.

public interface IUserAdministration
{
    Task<IReadOnlyList<UserAccount>> AllAsync();
    Task<IReadOnlyList<RoleRecord>> ActiveRolesAsync();
    Task<AdministrationResult> SaveAsync(string? id, string displayName, string username, string? password, string roleId, bool active);
}

public interface IRoleAdministration
{
    Task<IReadOnlyList<RoleRecord>> AllAsync();
    Task<int> AssignedAccountCountAsync(string roleId);
    Task<AdministrationResult> SaveAsync(string? id, string name, string description, bool active,
        IReadOnlySet<PosPermission> claims, bool confirmAccessReduction = false);
    Task<AdministrationResult> DeleteAsync(string roleId);
}

public interface IPaymentConfigurationService
{
    Task<bool> PayOsCredentialsConfiguredAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(PaymentSettings requested, string apiKey, string checksumKey, string administratorPassword,
        CancellationToken cancellationToken = default);
    Task DeletePayOsCredentialsAsync(string administratorPassword, CancellationToken cancellationToken = default);
}

public interface IManagerApprovalService
{
    Task<UserAccount> ApproveAsync(string username, string password, PosPermission requiredPermission,
        CancellationToken cancellationToken = default);
}

public interface ISelfOrderWorkflow
{
    /// <summary>Raised in-process only; a LAN Client refreshes explicitly.</summary>
    event EventHandler? RequestsChanged;
    Task<SelfOrderSessionIssue> IssueShopAsync(SelfOrderRoutingMode routingMode, string publicBaseUrl, CancellationToken cancellationToken = default);
    Task RevokeAsync(string sessionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SelfOrderRequest>> RequestsAsync(int limit = 100, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SelfOrderSession>> SessionsAsync(CancellationToken cancellationToken = default);
    Task<SelfOrderRequest> AcceptAsync(string requestId, string actorId, string? workSessionId = null, CancellationToken cancellationToken = default);
    Task<SelfOrderRequest> RejectAsync(string requestId, string actorId, string reason, CancellationToken cancellationToken = default);
}

public interface IWaiterWorkflow
{
    /// <summary>Raised in-process only; a LAN Client refreshes explicitly.</summary>
    event EventHandler? BillsChanged;
    Task<WaiterPairingIssue> IssuePairingAsync(UserAccount actor, CancellationToken cancellationToken = default);
    Task RevokeAsync(UserAccount actor, string deviceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WaiterDevice>> DevicesAsync(UserAccount actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WaiterAudit>> AuditAsync(UserAccount actor, int limit = 100, CancellationToken cancellationToken = default);
}

public interface IOnlineOrderWorkflow
{
    Task SaveMappingAsync(ExternalCatalogMapping mapping, UserAccount actor, CancellationToken cancellationToken = default);
    Task<OnlineOrder> ImportAsync(OnlineOrderSubmission submission, CancellationToken cancellationToken = default);
    Task<OnlineOrder> ReprocessAsync(string id, UserAccount actor, CancellationToken cancellationToken = default);
    Task<OnlineOrder> StartPreparingAsync(string id, UserAccount actor, string? workSessionId, CancellationToken cancellationToken = default);
    Task<OnlineOrder> CompleteAsync(string id, UserAccount actor, WorkSession workSession, CancellationToken cancellationToken = default);
    Task<OnlineOrder> CancelAsync(string id, UserAccount actor, string reason, CancellationToken cancellationToken = default);
}

/// <summary>Status of the Server's guest/waiter LAN web host. URLs are the Server's addresses.</summary>
public sealed record SelfOrderLanHostStatus(bool Enabled, bool WaiterEnabled, bool IsRunning, string? StartError,
    string PublicBaseUrl, string WaiterBaseUrl)
{
    public string WaiterPairUrl(string code) => string.IsNullOrWhiteSpace(PublicBaseUrl)
        ? ""
        : new Uri(new Uri(PublicBaseUrl), $"waiter?pair={Uri.EscapeDataString(code)}").ToString();
}

/// <summary>Control surface of the guest/waiter LAN web host. It always runs on the Server device.</summary>
public interface ISelfOrderLanHost
{
    Task<SelfOrderLanHostStatus> StatusAsync(CancellationToken cancellationToken = default);
    Task StartAsync(CancellationToken cancellationToken = default);
    Task ReloadSettingsAsync(CancellationToken cancellationToken = default);
}

/// <summary>Authoritative account/shift of the current actor, as the Server sees it.</summary>
public sealed record LanRemoteSessionState(UserAccount User, WorkSession? WorkSession);

/// <summary>Session operations a LAN Client performs on the Server for its own bearer actor.</summary>
public interface ILanRemoteSessionService
{
    Task<LanRemoteSessionState> CurrentAsync();
    Task<AdministrationResult> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null);
}

/// <summary>Server implementation: runs inside the request actor scope, so it only ever sees the remote actor.</summary>
public sealed class LanRemoteSessionService(AuthSession auth) : ILanRemoteSessionService
{
    public Task<LanRemoteSessionState> CurrentAsync()
    {
        if (PosRequestActorScope.Current is null || auth.User is not { } user)
            throw new UnauthorizedAccessException("Phiên máy khách không hợp lệ.");
        return Task.FromResult(new LanRemoteSessionState(user, auth.WorkSession));
    }

    public async Task<AdministrationResult> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null)
    {
        if (PosRequestActorScope.Current is null) throw new UnauthorizedAccessException("Phiên máy khách không hợp lệ.");
        var (success, error) = await auth.OpenShiftAsync(template, openingCash, businessDate);
        return new AdministrationResult(success, error);
    }
}
