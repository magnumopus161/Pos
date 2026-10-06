using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using Pos.App;
using Pos.Core;
using Pos.Data;

namespace Pos.App.Tests;

/// <summary>
/// Shared remote service layer: a LAN Client page calls the same service contract as the Server UI and the
/// Server runs its own service graph for the bearer's actor. These tests prove identity binding, the
/// Server's authorization still applies, faults keep their type/message, and every catalogued contract
/// can be proxied and serialized.
/// </summary>
public sealed class LanRemoteServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    private static UserAccount Account(string id, IReadOnlySet<PosPermission> permissions, string hash = "server-hash") =>
        new(id, id, id.ToUpperInvariant(), "Người " + id, UserRole.Cashier, hash, permissions, true, Now, Now);

    private static WorkSession Shift(string id, string userId) =>
        new(id, userId, "Người " + userId, UserRole.Cashier, DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, Now);

    [Fact]
    public async Task Request_scope_binds_the_remote_actor_without_touching_the_server_ui_identity()
    {
        var users = new MemoryUsers();
        var shifts = new MemoryShifts();
        var hasher = new Pbkdf2PasswordHasher();
        var admin = Account("admin", PermissionClaimCatalog.EveryPermission, hasher.Hash("password"));
        users.Add(admin);
        var auth = new AuthSession(users, shifts, hasher);
        Assert.True((await auth.LoginAsync("admin", "password")).Success);

        var remote = new PosRequestActor(Account("cashier", AccessPolicy.CashierDefaults), Shift("shift-c", "cashier"));
        using (PosRequestActorScope.Enter(remote))
        {
            Assert.Equal("cashier", auth.User!.Id);
            Assert.Equal("shift-c", auth.WorkSession!.Id);
            Assert.True(auth.HasPermission(PosPermission.SalesAccess));
            Assert.False(auth.HasPermission(PosPermission.SettingsManage));
            await Assert.ThrowsAsync<InvalidOperationException>(() => auth.LoginAsync("admin", "password"));
            Assert.Throws<InvalidOperationException>(auth.Logout);
            await auth.RefreshAsync(); // no-op for a request actor
        }

        Assert.Equal("admin", auth.User!.Id);
        Assert.True(auth.HasPermission(PosPermission.SettingsManage));
        Assert.Null(auth.WorkSession);
    }

    [Fact]
    public async Task Remote_open_shift_persists_for_the_remote_actor_only()
    {
        var users = new MemoryUsers();
        var shifts = new MemoryShifts();
        var auth = new AuthSession(users, shifts, new Pbkdf2PasswordHasher());
        var service = new LanRemoteSessionService(auth);
        var cashier = Account("cashier", AccessPolicy.CashierDefaults);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.OpenShiftAsync(WorkShiftTemplate.Defaults[0], 100));
        using (PosRequestActorScope.Enter(new PosRequestActor(cashier, null)))
        {
            var result = await service.OpenShiftAsync(WorkShiftTemplate.Defaults[0], 250_000);
            Assert.True(result.Success);
        }
        var opened = Assert.Single(shifts.Saved);
        Assert.Equal("cashier", opened.UserId);
        Assert.Equal(250_000, opened.OpeningCash);
        Assert.Null(auth.User);
        Assert.Null(auth.WorkSession);

        using (PosRequestActorScope.Enter(new PosRequestActor(cashier, opened)))
        {
            var state = await service.CurrentAsync();
            Assert.Equal("cashier", state.User.Id);
            Assert.Equal(opened.Id, state.WorkSession!.Id);
        }
    }

    [Fact]
    public async Task Proxy_round_trip_preserves_results_faults_and_server_authorization()
    {
        var auth = new AuthSession(new MemoryUsers(), new MemoryShifts(), new Pbkdf2PasswordHasher());
        var inner = new MemoryCategories();
        var server = new AuthorizedCategoryStore(inner, auth);
        var dispatcher = new LanRemoteServiceDispatcher(type => type == typeof(ICategoryStore) ? server : null);
        var manager = new PosRequestActor(Account("manager", new HashSet<PosPermission> { PosPermission.CatalogManage }), Shift("s1", "manager"));
        var cashier = new PosRequestActor(Account("cashier", AccessPolicy.CashierDefaults), Shift("s2", "cashier"));

        var asManager = LanRemoteServiceProxy.Create<ICategoryStore>(new InProcessInvoker(dispatcher, manager));
        await asManager.SaveAsync(new Category("drinks", "Đồ uống"));
        Assert.Equal("Đồ uống", Assert.Single(await asManager.AllAsync()).Name);

        // The Server's own wrapper decides; the Client gets the same exception type.
        var asCashier = LanRemoteServiceProxy.Create<ICategoryStore>(new InProcessInvoker(dispatcher, cashier));
        Assert.Single(await asCashier.AllAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => asCashier.SaveAsync(new Category("x", "X")));
        Assert.Single(inner.Items);

        // Business validation messages reach the shared page unchanged.
        inner.FailNextWith = new InvalidOperationException("Tên danh mục đã tồn tại.");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => asManager.SaveAsync(new Category("dup", "Đồ uống")));
        Assert.Equal("Tên danh mục đã tồn tại.", error.Message);

        // Unknown failures never leak internal details.
        inner.FailNextWith = new Exception("SQLite path C:\\secret\\pos.db3");
        var hidden = await Assert.ThrowsAsync<InvalidOperationException>(() => asManager.SaveAsync(new Category("y", "Y")));
        Assert.DoesNotContain("secret", hidden.Message);

        Assert.Null(auth.User); // Server UI identity never changed
    }

    [Fact]
    public async Task Route_level_permission_and_open_shift_are_enforced_before_the_service_runs()
    {
        var calls = 0;
        var dispatcher = new LanRemoteServiceDispatcher(_ => { calls++; return new MemoryCategories(); });
        var call = new LanServiceCall(typeof(ICategoryStore).FullName!, Signature<ICategoryStore>("AllAsync"), []);

        var noPermission = new PosRequestActor(Account("u", new HashSet<PosPermission> { PosPermission.AttendanceClock }), Shift("s", "u"));
        var denied = await dispatcher.DispatchAsync(call, noPermission);
        Assert.Equal("Unauthorized", denied.Reply!.Fault!.Kind);

        var noShift = new PosRequestActor(Account("u", AccessPolicy.CashierDefaults), null);
        Assert.Equal("Unauthorized", (await dispatcher.DispatchAsync(call, noShift)).Reply!.Fault!.Kind);
        Assert.Equal(0, calls);

        var unknown = await dispatcher.DispatchAsync(call with { Service = "Pos.Data.SqliteOrderStore" }, noShift);
        Assert.Equal(LanServiceDispatchStatus.NotFound, unknown.Status);
        var wrongMethod = await dispatcher.DispatchAsync(call with { Method = "Delete(System.String)" },
            new PosRequestActor(Account("u", AccessPolicy.CashierDefaults), Shift("s", "u")));
        Assert.Equal(LanServiceDispatchStatus.NotFound, wrongMethod.Status);
    }

    [Fact]
    public async Task Account_writes_through_the_raw_user_store_are_denied_and_hashes_never_leave_the_server()
    {
        var users = new MemoryUsers();
        users.Add(Account("admin", PermissionClaimCatalog.EveryPermission, "PBKDF2$secret"));
        var dispatcher = new LanRemoteServiceDispatcher(type => type == typeof(IUserStore) ? users : null);
        var admin = new PosRequestActor(users.Items[0], Shift("s", "admin"));
        var proxy = LanRemoteServiceProxy.Create<IUserStore>(new InProcessInvoker(dispatcher, admin));

        var listed = Assert.Single(await proxy.AllAsync());
        Assert.Equal("", listed.PasswordHash);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => proxy.SaveAsync(listed with { PasswordHash = "" }));
        Assert.Equal("PBKDF2$secret", users.Items[0].PasswordHash);
    }

    [Fact]
    public async Task Actor_and_shift_arguments_are_bound_to_the_bearer_and_approvers_need_a_server_grant()
    {
        var users = new MemoryUsers();
        var hasher = new Pbkdf2PasswordHasher();
        var manager = Account("manager", new HashSet<PosPermission> { PosPermission.DiscountOverrideLimit }, hasher.Hash("manager-pass"));
        var cashierAccount = Account("cashier", AccessPolicy.CashierDefaults);
        users.Add(manager);
        users.Add(cashierAccount);
        var probe = new ActorProbe();
        var approvals = new ManagerApprovalService(users, hasher);
        var dispatcher = new LanRemoteServiceDispatcher(type =>
                type == typeof(IActorProbe) ? probe : type == typeof(IManagerApprovalService) ? approvals : type == typeof(IUserStore) ? users : null,
            [new(typeof(IActorProbe), []), new(typeof(IManagerApprovalService), [])]);
        var cashier = new PosRequestActor(cashierAccount, Shift("shift-1", "cashier"));
        var proxy = LanRemoteServiceProxy.Create<IActorProbe>(new InProcessInvoker(dispatcher, cashier));

        // The Client copy (no hash, stale display) is replaced by the Server's account and shift records.
        await proxy.RunAsync(cashierAccount with { PasswordHash = "", DisplayName = "khác" }, Shift("shift-1", "cashier"), "cashier", "shift-1", null);
        Assert.Equal("server-hash", probe.Actor!.PasswordHash);

        // Whatever identity the payload names (another user, another shift, a "session" placeholder), the
        // Server runs the call as the bearer, exactly as its own Authorized* wrappers substitute the actor.
        await proxy.RunAsync(manager, Shift("other", "manager"), "manager", "other", null);
        Assert.Equal(("cashier", "shift-1", "cashier", "shift-1"),
            (probe.Actor!.Id, probe.WorkSession!.Id, probe.ActorId, probe.WorkSessionId));
        await proxy.RunAsync(cashierAccount, Shift("shift-1", "cashier"), "session", null!, null);
        Assert.Equal(("cashier", "shift-1"), (probe.ActorId, probe.WorkSessionId));

        // A forged approver is refused until the manager actually approved through this Server.
        var forged = manager with { PasswordHash = "" };
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => proxy.RunAsync(cashierAccount, Shift("shift-1", "cashier"), "cashier", "shift-1", forged));
        var approval = LanRemoteServiceProxy.Create<IManagerApprovalService>(new InProcessInvoker(dispatcher, cashier));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => approval.ApproveAsync("manager", "wrong", PosPermission.DiscountOverrideLimit));
        var approver = await approval.ApproveAsync("manager", "manager-pass", PosPermission.DiscountOverrideLimit);
        Assert.Equal("", approver.PasswordHash);
        await proxy.RunAsync(cashierAccount, Shift("shift-1", "cashier"), "cashier", "shift-1", approver);
        Assert.Equal(manager.PasswordHash, probe.Approver!.PasswordHash);
    }

    [Fact]
    public void Every_catalogued_contract_can_be_proxied_and_its_wire_types_deserialize()
    {
        var invoker = new InProcessInvoker(new LanRemoteServiceDispatcher(_ => null), new PosRequestActor(Account("x", new HashSet<PosPermission>()), null));
        var failures = new List<string>();
        var visited = new HashSet<Type>();
        foreach (var rule in LanRemoteServiceCatalog.Rules)
        {
            Assert.True(rule.Contract.IsInterface, rule.Name);
            Assert.NotNull(LanRemoteServiceProxy.Create(rule.Contract, invoker));
            foreach (var method in LanRemoteServiceSignature.Methods(rule.Contract))
            {
                var types = LanRemoteServiceSignature.WireParameters(method).Select(parameter => parameter.ParameterType).ToList();
                if (LanRemoteServiceSignature.PayloadType(method) is { } payload) types.Add(payload);
                foreach (var type in types) Check(type, $"{rule.Contract.Name}.{method.Name}", failures, visited);
            }
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
        Assert.Equal(LanRemoteServiceCatalog.Rules.Count, LanRemoteServiceCatalog.Rules.Select(rule => rule.Name).Distinct().Count());
        Assert.DoesNotContain(LanRemoteServiceCatalog.Rules, rule =>
            rule.Contract == typeof(ISalesBillWorkspace) || rule.Contract == typeof(ICheckoutGateway) ||
            rule.Contract == typeof(IPaymentSecretResolver) || rule.Contract == typeof(ICloudSecretResolver) ||
            rule.Contract == typeof(IPasswordHasher) || rule.Contract == typeof(IWorkSessionStore) || rule.Contract == typeof(IPosSession));
    }

    [Fact]
    public async Task Pinned_https_route_executes_shared_services_for_the_bearer()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-services-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, Now, Now)));
            await users.SaveAsync(new UserAccount("cashier", "cashier", "CASHIER", "Thu ngân",
                UserRole.Cashier, hasher.Hash("password"), AccessPolicy.CashierDefaults, true, Now, Now));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, Now));

            var serverUi = new AuthSession(users, shifts, hasher);
            var categories = new AuthorizedCategoryStore(new SqliteCategoryStore(database), serverUi);
            var sessions = new LanSessionRegistry(users, shifts, hasher);
            var dispatcher = new LanRemoteServiceDispatcher(type =>
                type == typeof(ICategoryStore) ? categories :
                type == typeof(ILanRemoteSessionService) ? new LanRemoteSessionService(serverUi) : null);
            var license = new LicenseStatus(LicenseState.Active, Now, Now.AddDays(30), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables]);
            using var host = new LanServerHost(sessions, new FixedLicense(license), root,
                ["app", "--lan-listen=127.0.0.1", $"--lan-port={FreePort()}"]).WithSharedServices(dispatcher);
            await host.StartAsync();

            using var admin = new LanPinnedClient(host.Origin, host.CertificateSha256!);
            var adminCategories = LanRemoteServiceProxy.Create<ICategoryStore>(admin);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(adminCategories.AllAsync); // anonymous
            Assert.True(await admin.LoginAsync("admin", "password"));
            await adminCategories.SaveAsync(new Category("remote", "Từ máy khách"));
            Assert.Contains(await new SqliteCategoryStore(database).AllAsync(), item => item.Id == "remote");
            Assert.Contains(await adminCategories.AllAsync(), item => item.Id == "remote");

            // The cashier has no shift yet: open it on the Server through the shared session contract.
            using var cashier = new LanPinnedClient(host.Origin, host.CertificateSha256!);
            Assert.True(await cashier.LoginAsync("cashier", "password"));
            var cashierCategories = LanRemoteServiceProxy.Create<ICategoryStore>(cashier);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(cashierCategories.AllAsync);
            var session = LanRemoteServiceProxy.Create<ILanRemoteSessionService>(cashier);
            Assert.True((await session.OpenShiftAsync(WorkShiftTemplate.Defaults[0], 50_000)).Success);
            var state = await session.CurrentAsync();
            Assert.Equal("cashier", state.User.Id);
            Assert.Equal("", state.User.PasswordHash);
            Assert.Equal(50_000, state.WorkSession!.OpeningCash);
            Assert.Contains(await cashierCategories.AllAsync(), item => item.Id == "remote");
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => cashierCategories.SaveAsync(new Category("nope", "Không")));

            Assert.Null(serverUi.User); // Server UI stayed signed out throughout
            await admin.LogoutAsync();
            await Assert.ThrowsAsync<UnauthorizedAccessException>(adminCategories.AllAsync);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static string Signature<T>(string name) =>
        LanRemoteServiceSignature.Of(LanRemoteServiceSignature.Methods(typeof(T)).First(method => method.Name == name));

    private static void Check(Type type, string owner, List<string> failures, HashSet<Type> visited)
    {
        if (Nullable.GetUnderlyingType(type) is { } underlying) type = underlying;
        if (!visited.Add(type)) return;
        if (type.IsGenericType && type.GetGenericTypeDefinition() is var definition &&
            (definition == typeof(IReadOnlyList<>) || definition == typeof(IReadOnlyCollection<>) || definition == typeof(IEnumerable<>) ||
             definition == typeof(IReadOnlySet<>) || definition == typeof(List<>) || definition == typeof(IList<>) || definition == typeof(HashSet<>) ||
             definition == typeof(IReadOnlyDictionary<,>) || definition == typeof(Dictionary<,>) || definition == typeof(ValueTuple<,>) ||
             definition == typeof(ValueTuple<,,>)))
        {
            foreach (var argument in type.GetGenericArguments()) Check(argument, owner, failures, visited);
            return;
        }
        if (type.IsArray) { Check(type.GetElementType()!, owner, failures, visited); return; }
        if (type.Namespace?.StartsWith("Pos.", StringComparison.Ordinal) != true || type.IsEnum) return;
        if (type.IsInterface || type.IsAbstract) { failures.Add($"{owner}: {type.Name} is not concrete"); return; }
        try { JsonSerializer.Deserialize("{}", type, LanRemoteServiceJson.Options); }
        catch (Exception error) when (error is NotSupportedException or InvalidOperationException)
        {
            failures.Add($"{owner}: {type.Name}: {error.Message}");
        }
        catch (Exception) { /* Missing required data is fine; only unsupported shapes matter. */ }
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            Check(property.PropertyType, owner + "." + type.Name, failures, visited);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    public interface IActorProbe
    {
        Task RunAsync(UserAccount actor, WorkSession workSession, string actorId, string workSessionId, UserAccount? approver);
    }

    private sealed class ActorProbe : IActorProbe
    {
        public UserAccount? Actor { get; private set; }
        public WorkSession? WorkSession { get; private set; }
        public string? ActorId { get; private set; }
        public string? WorkSessionId { get; private set; }
        public UserAccount? Approver { get; private set; }
        public Task RunAsync(UserAccount actor, WorkSession workSession, string actorId, string workSessionId, UserAccount? approver)
        {
            (Actor, WorkSession, ActorId, WorkSessionId, Approver) = (actor, workSession, actorId, workSessionId, approver);
            return Task.CompletedTask;
        }
    }

    private sealed class InProcessInvoker(LanRemoteServiceDispatcher dispatcher, PosRequestActor actor) : ILanServiceInvoker
    {
        public async Task<JsonElement?> InvokeServiceAsync(LanServiceCall call, CancellationToken cancellationToken = default)
        {
            // Through JSON both ways, exactly as on the wire.
            var wire = JsonSerializer.Deserialize<LanServiceCall>(JsonSerializer.Serialize(call, LanRemoteServiceJson.Options), LanRemoteServiceJson.Options)!;
            var result = await dispatcher.DispatchAsync(wire, actor, cancellationToken);
            if (result.Status != LanServiceDispatchStatus.Ok)
                throw result.Status == LanServiceDispatchStatus.Forbidden
                    ? new UnauthorizedAccessException("forbidden")
                    : new NotSupportedException(result.Status.ToString());
            var reply = JsonSerializer.Deserialize<LanServiceReply>(JsonSerializer.Serialize(result.Reply, LanRemoteServiceJson.Options), LanRemoteServiceJson.Options)!;
            if (reply.Fault is { } fault) throw LanRemoteServiceFaults.ToException(fault);
            return reply.Value;
        }
    }

    private sealed class FixedLicense(LicenseStatus status) : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);
    }

    private sealed class MemoryCategories : ICategoryStore
    {
        public List<Category> Items { get; } = [];
        public Exception? FailNextWith { get; set; }
        public Task<IReadOnlyList<Category>> AllAsync() => Task.FromResult<IReadOnlyList<Category>>(Items.ToArray());
        public Task SaveAsync(Category category)
        {
            if (FailNextWith is { } failure) { FailNextWith = null; throw failure; }
            Items.RemoveAll(item => item.Id == category.Id);
            Items.Add(category);
            return Task.CompletedTask;
        }
        public Task ArchiveAsync(string id) => Task.CompletedTask;
        public Task DeleteAsync(string id) { Items.RemoveAll(item => item.Id == id); return Task.CompletedTask; }
    }

    private sealed class MemoryUsers : IUserStore
    {
        public List<UserAccount> Items { get; } = [];
        public void Add(UserAccount account) => Items.Add(account);
        public Task<int> CountAsync() => Task.FromResult(Items.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(Items.ToArray());
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) =>
            Task.FromResult(Items.FirstOrDefault(item => item.NormalizedUsername == normalizedUsername));
        public Task<bool> TryCreateFirstAsync(UserAccount user) { Items.Add(user); return Task.FromResult(true); }
        public Task SaveAsync(UserAccount user) { Items.RemoveAll(item => item.Id == user.Id); Items.Add(user); return Task.CompletedTask; }
    }

    private sealed class MemoryShifts : IWorkSessionStore
    {
        public List<WorkSession> Saved { get; } = [];
        public Task SaveAsync(WorkSession session) { Saved.Add(session); return Task.CompletedTask; }
        public Task<WorkSession?> FindOpenForUserAsync(string userId) =>
            Task.FromResult(Saved.LastOrDefault(item => item.UserId == userId && item.Status == WorkSessionStatus.Open));
    }
}
