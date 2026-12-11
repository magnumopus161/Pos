using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Pos.Core;
using Pos.Uno.Services;
using Pos.Data;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanSharedBillSaveCompositionTests
{
    [Fact]
    public void Actual_client_composition_wires_authoritative_workspace_and_durable_workflow()
    {
        var services = new ServiceCollection();
            services.AddPosUnoServices(new PosUnoRuntimeOptions(DataDirectoryOverride: Path.GetTempPath(), AcquireAuthorityLease: false, CommandLineArgs: [], Role: PosAppRole.LanClient));
        var workspace = Assert.Single(services.Where(d => d.ServiceType == typeof(ISalesBillWorkspace)));
        Assert.Equal(typeof(LanSalesBillWorkspace), workspace.ImplementationType);
        Assert.Contains(services, d => d.ServiceType == typeof(LanDraftBillWorkflow));
        Assert.Contains(services, d => d.ServiceType == typeof(ILanDraftBillIntentStore));
        Assert.Contains(services, d => d.ServiceType == typeof(ILanBillEditIntentStore));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Composed_shared_save_uses_real_server_pricing_and_discount_permissions(bool discountAllowed)
    {
        var path = Path.Combine(Path.GetTempPath(), $"shared-save-{Guid.NewGuid():N}.db");
        try
        {
            await new SqliteProductStore(path).SaveAsync(new Product("tea", "Server tea", 20_000m, "Drinks"));
            await new SqliteSettingsStore(path).SetVatRateAsync(.08m);
            var users = new SqliteUserStore(path);
            var now = DateTimeOffset.UtcNow;
            var claims = PermissionClaimCatalog.EveryPermission;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, new Pbkdf2PasswordHasher().Hash("Synthetic-123!"), claims, true, now, now)));
            var actor = "admin";
            if (!discountAllowed)
            {
                var role = new RoleRecord("limited", "Limited", "LIMITED", "Synthetic", true,
                    new HashSet<PosPermission> { PosPermission.SalesAccess }, now, now);
                Assert.True((await ((IRoleStore)users).SaveManagedAsync(role, "admin", claims, confirmAccessReduction: true)).Success);
                Assert.True((await users.SaveManagedAsync(new UserAccount("limited", "limited", "LIMITED", "Limited",
                    role.Id, role.Name, true, new Pbkdf2PasswordHasher().Hash("Synthetic-123!"), role.Claims, true, now, now), "admin", claims)).Success);
                actor = "limited";
            }
            var cart = new Cart();
            // Deliberately tampered local rate and discount money. The Client displays the Server's CURRENT policy
            // revision (the real UI adopts it from the catalogue), so the Server still reprices from its own rate.
            var serverPolicy = await new SqliteSettingsStore(path).GetVatPolicyAsync();
            cart.SetVatPolicy(new VatPolicy(.01m, serverPolicy.Mode, serverPolicy.Revision));
            cart.AddConfigured(new Product("tea", "Client tea", 1m, "Drinks"), [], "", 2);
            cart.ApplyAdjustment(new("provisional", PriceAdjustmentSource.Manual, PriceAdjustmentKind.Percentage,
                "Discount", 10m, 1m, "Synthetic discount", actor, actor));
            var session = DispatchProxy.Create<IPosSession, LanSalesBillWorkspaceTests.SessionProxy>();
            ((LanSalesBillWorkspaceTests.SessionProxy)(object)session).Actor = actor;
            var client = DispatchProxy.Create<ILanBusinessClient, ServerProxy>();
            var proxy = (ServerProxy)(object)client;
            proxy.Bills = new SqliteOpenBillStore(path); proxy.Actor = actor;
            var intents = new IntentStore();
            var services = new ServiceCollection();
            services.AddPosUnoServices(new PosUnoRuntimeOptions(DataDirectoryOverride: Path.GetTempPath(), AcquireAuthorityLease: false, CommandLineArgs: [], Role: PosAppRole.LanClient));
            services.RemoveAll<IPosSession>(); services.AddSingleton(session);
            services.RemoveAll<ILanBusinessClient>(); services.AddSingleton(client);
            services.RemoveAll<ILanDraftBillIntentStore>(); services.AddSingleton<ILanDraftBillIntentStore>(intents);
            services.RemoveAll<ILanBillEditIntentStore>(); services.AddSingleton<ILanBillEditIntentStore>(intents);
            services.AddSingleton(cart);
            using var provider = services.BuildServiceProvider();
            var workspace = Assert.IsType<LanSalesBillWorkspace>(provider.GetRequiredService<ISalesBillWorkspace>());
            if (discountAllowed)
            {
                var saved = Assert.IsType<OpenBill>(await workspace.SaveCurrentAsync());
                Assert.Equal(38_880m, saved.RestoreCart().Total);
                Assert.Equal(4_000m, Assert.Single(cart.Adjustments).Amount);
                Assert.Equal(20_000m, Assert.Single(cart.Lines).UnitPrice);
                Assert.Equal(.08m, cart.VatRate);
                Assert.Null(intents.Pending);
                Assert.Single(await proxy.Bills.ActiveAsync());
            }
            else
            {
                // The client still advertises all permissions: only the real Server actor may authorize the discount.
                await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.SaveCurrentAsync());
                Assert.Empty(await proxy.Bills.ActiveAsync());
                Assert.NotNull(intents.Pending);
                Assert.Null(cart.OpenBillId);
            }
            Assert.Equal(1, proxy.Posts);
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    [Fact]
    public async Task A_stale_vat_policy_revision_refuses_the_save_refreshes_the_cart_discards_the_intent_and_creates_no_bill()
    {
        var path = Path.Combine(Path.GetTempPath(), $"shared-save-vat-{Guid.NewGuid():N}.db");
        try
        {
            await new SqliteProductStore(path).SaveAsync(new Product("tea", "Server tea", 20_000m, "Drinks"));
            // The owner switched to tax-inclusive 10% (revision 1) while this Client still displays the legacy policy.
            var policy = await new SqliteSettingsStore(path).SetVatPolicyAsync(.10m, VatPricingMode.TaxInclusive);
            var users = new SqliteUserStore(path);
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, new Pbkdf2PasswordHasher().Hash("Synthetic-123!"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var cart = new Cart();
            Assert.Equal(0, cart.VatPolicyRevision);
            cart.AddConfigured(new Product("tea", "Server tea", 20_000m, "Drinks"), [], "", 2);
            var session = DispatchProxy.Create<IPosSession, LanSalesBillWorkspaceTests.SessionProxy>();
            ((LanSalesBillWorkspaceTests.SessionProxy)(object)session).Actor = "admin";
            var client = DispatchProxy.Create<ILanBusinessClient, ServerProxy>();
            var proxy = (ServerProxy)(object)client;
            proxy.Bills = new SqliteOpenBillStore(path); proxy.Actor = "admin";
            var intents = new IntentStore();
            var services = new ServiceCollection();
            services.AddPosUnoServices(new PosUnoRuntimeOptions(DataDirectoryOverride: Path.GetTempPath(), AcquireAuthorityLease: false, CommandLineArgs: [], Role: PosAppRole.LanClient));
            services.RemoveAll<IPosSession>(); services.AddSingleton(session);
            services.RemoveAll<ILanBusinessClient>(); services.AddSingleton(client);
            services.RemoveAll<ILanDraftBillIntentStore>(); services.AddSingleton<ILanDraftBillIntentStore>(intents);
            services.RemoveAll<ILanBillEditIntentStore>(); services.AddSingleton<ILanBillEditIntentStore>(intents);
            services.AddSingleton(cart);
            using var provider = services.BuildServiceProvider();
            var workspace = Assert.IsType<LanSalesBillWorkspace>(provider.GetRequiredService<ISalesBillWorkspace>());

            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => workspace.SaveCurrentAsync());

            Assert.Contains("VAT", refused.Message);
            Assert.Null(intents.Pending); // definitive refusal: the old command id is never resent
            Assert.Empty(await proxy.Bills.ActiveAsync()); // nothing persisted
            Assert.Equal(VatPricingMode.TaxInclusive, cart.VatMode); // cart refreshed to the Server's policy
            Assert.Equal(policy.Revision, cart.VatPolicyRevision);
            Assert.Equal(40_000m, cart.Total);

            var saved = Assert.IsType<OpenBill>(await workspace.SaveCurrentAsync()); // review + save again with a NEW intent
            Assert.Equal(40_000m, saved.RestoreCart().Total);
            Assert.Equal(2, proxy.Posts);
            Assert.Single(await proxy.Bills.ActiveAsync());
        }
        finally { try { File.Delete(path); } catch (IOException) { } }
    }

    public class ServerProxy : DispatchProxy
    {
        public SqliteOpenBillStore Bills = null!;
        public string Actor = "admin";
        public int Posts;
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            nameof(ILanBusinessClient.SaveDraftBillAsync) => Save((LanSaveDraftBillCommand)args![0]!),
            nameof(ILanBusinessClient.FindDraftBillReceiptAsync) => Bills.FindDraftBillReceiptAsync((LanSaveDraftBillCommand)args![0]!, Actor, "shift"),
            nameof(ILanBusinessClient.SalesBillSnapshotAsync) => Snapshot((string)args![0]!),
            _ => throw new NotSupportedException(method.Name)
        };
        private Task<LanDraftBillResult?> Save(LanSaveDraftBillCommand command)
        {
            Posts++;
            return SaveCore(command);
        }
        private async Task<LanDraftBillResult?> SaveCore(LanSaveDraftBillCommand command) => await Bills.SaveDraftBillAsync(command, Actor, "shift");
        private async Task<LanSalesBillSnapshot?> Snapshot(string id) => (await Bills.FindAsync(id)) is { } bill ? LanSalesBillSnapshot.FromBill(bill) : null;
    }

    private sealed class IntentStore : ILanDraftBillIntentStore, ILanBillEditIntentStore
    {
        public LanSaveDraftBillCommand? Pending;
        public Task SavePendingDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId, CancellationToken cancellationToken = default)
        { Pending = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(JsonSerializer.Serialize(command)); return Task.CompletedTask; }
        public Task<LanDraftBillIntentLoadResult> LoadPendingDraftBillAsync(string actorId, string shiftId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pending is null ? LanDraftBillIntentLoadResult.None() : LanDraftBillIntentLoadResult.Restored(Pending));
        public Task ClearPendingDraftBillAsync(Guid commandId, string actorId, string shiftId, CancellationToken cancellationToken = default)
        { if (Pending?.CommandId == commandId) Pending = null; return Task.CompletedTask; }
        public Task SavePendingBillEditAsync(LanBillEditIntent intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanBillEditIntentLoadResult> LoadPendingBillEditAsync(CancellationToken cancellationToken = default) => Task.FromResult(new LanBillEditIntentLoadResult(LanBillEditIntentLoadStatus.None));
        public Task ClearPendingBillEditAsync(Guid commandId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}