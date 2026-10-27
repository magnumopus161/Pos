using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Pos.App;
using Pos.Core;
using Pos.Data;

namespace Pos.App.Tests;

/// <summary>
/// The shared sales UI reads one redacted server projection on a LAN Client. These tests prove the
/// projection is authoritative, authorised per request, complete enough for the same UI, free of
/// admin/secret state, and that the Client adapters fail closed instead of becoming a local authority.
/// </summary>
public sealed class LanSalesCatalogTests
{
    [Fact]
    public async Task Pinned_catalog_projection_matches_server_stores_and_is_authorized_per_request()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-catalog-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));

            var categories = new SqliteCategoryStore(database);
            await categories.SaveAsync(new Category("drinks", "Đồ uống"));
            await categories.SaveAsync(new Category("hidden", "Ẩn", IsActive: false));
            var products = new SqliteProductStore(database);
            await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống", null, true, false, "drinks"));
            await products.SaveAsync(new Product("old", "Món cũ", 10_000m, "Đồ uống", null, true, true, "drinks"));
            await products.SaveAsync(new Product("off", "Hết món", 10_000m, "Đồ uống", null, false, false, "drinks"));
            var groups = new SqliteOptionGroupStore(database);
            await groups.SaveAsync(new MenuOptionGroup("size", "Cỡ", OptionSelectionMode.Single, 1, 1, 0,
                Values: [new("m", "M", 0m, 0, IsDefault: true), new("l", "L", 5_000m, 1)]));
            var assignments = new SqliteProductOptionAssignmentStore(database);
            await assignments.SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
            var combos = new SqliteComboStore(database);
            await combos.SaveAsync(new ComboProduct("combo", "Combo trà", 45_000m, 0, Slots:
                [new ComboSlot("slot", "Đồ uống", 1, 0, EligibleProductIds: ["tea"])]));
            var settings = new SqliteSettingsStore(database);
            await settings.SetVatRateAsync(0.08m);

            // Production composition: one SQLite read transaction over raw stores, never UI-authorized wrappers.
            var reader = new SqliteLanSalesCatalogReader(database, products, categories, groups, assignments, combos, settings);
            var status = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables]);
            var port = FreePort();
            using var host = new LanServerHost(new LanSessionRegistry(users, shifts, hasher), new Fixed(status), root,
                ["app", "--lan-listen=127.0.0.1", $"--lan-port={port}"], products: products, salesCatalog: reader);
            await host.StartAsync();
            using var client = new LanPinnedClient(host.Origin, host.CertificateSha256!);

            Assert.Null(await client.SalesCatalogAsync()); // anonymous: no data before login
            Assert.True(await client.LoginAsync("admin", "password"));
            var catalog = Assert.IsType<LanSalesCatalogSnapshot>(await client.SalesCatalogAsync());

            // The first-run catalogue is seeded, so compare with the authoritative stores rather than a literal set.
            var expectedProducts = (await products.SellableAsync()).Where(item => item.IsAvailable && !item.IsArchived)
                .Select(item => item.Id).ToArray();
            Assert.Equal(expectedProducts, catalog.Products.Select(item => item.Id).ToArray());
            Assert.DoesNotContain(catalog.Products, item => item.Id is "old" or "off"); // archived/unavailable excluded
            Assert.Equal(20_000m, catalog.Products.Single(item => item.Id == "tea").Price);
            Assert.Contains(catalog.Categories, item => item.Id == "drinks");
            Assert.DoesNotContain(catalog.Categories, item => item.Id == "hidden"); // inactive excluded
            var group = Assert.Single(catalog.OptionGroups, item => item.Id == "size");
            Assert.Equal(["m", "l"], group.Values.Select(item => item.Id).ToArray());
            Assert.Equal(5_000m, group.Values.Single(item => item.Id == "l").PriceAdjustment);
            Assert.True(Assert.Single(catalog.OptionAssignments, item => item.ProductId == "tea").IsRequired);
            var combo = Assert.Single(catalog.Combos, item => item.Id == "combo");
            Assert.Equal(["tea"], combo.Slots.Single().EligibleProductIds.ToArray());
            Assert.Equal(0.08m, catalog.VatRate);
            Assert.False(string.IsNullOrWhiteSpace(catalog.Revision));
            Assert.Equal(catalog.Revision, (await client.SalesCatalogAsync())!.Revision);

            // The projection never carries payment/provider/host/secret configuration.
            var json = JsonSerializer.Serialize(catalog);
            foreach (var forbidden in new[] { "ApiKey", "Checksum", "ClientId", "PayOs", "Password", "Token", "PublicUrl" })
                Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);

            // A price change on the server is visible on the next projection with a new revision.
            await products.SaveAsync(new Product("tea", "Trà", 22_000m, "Đồ uống", null, true, false, "drinks"));
            var changed = (await client.SalesCatalogAsync())!;
            Assert.Equal(22_000m, changed.Products.Single(item => item.Id == "tea").Price);
            Assert.NotEqual(catalog.Revision, changed.Revision);

            await client.LogoutAsync();
            Assert.Null(await client.SalesCatalogAsync()); // revoked token cannot read the projection
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public async Task Client_catalog_adapters_fail_closed_and_reject_every_local_mutation()
    {
        var unavailable = new CatalogClient(null);
        var source = new LanClientSalesCatalogSource(unavailable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LanClientProductStore(source).SellableAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LanClientOperationalSettingsStore(source).GetVatRateAsync());

        var snapshot = new LanSalesCatalogSnapshot([new Product("tea", "Trà", 20_000m, "Đồ uống")],
            [new Category("drinks", "Đồ uống")], [], [new ProductOptionAssignment("tea", "size", 0)], [],
            0.08m, new FeatureToggleSettings(), new LoyaltyPolicy(), "rev");
        var live = new LanClientSalesCatalogSource(new CatalogClient(snapshot));
        Assert.Equal(0.08m, await new LanClientOperationalSettingsStore(live).GetVatRateAsync());
        Assert.Single(await new LanClientProductOptionAssignmentStore(live).ByProductAsync("tea"));
        Assert.Empty(await new LanClientProductOptionAssignmentStore(live).ByProductAsync("other"));

        await Assert.ThrowsAsync<NotSupportedException>(() => new LanClientProductStore(live).SaveAsync(snapshot.Products[0]));
        await Assert.ThrowsAsync<NotSupportedException>(() => new LanClientProductStore(live).DeleteAsync("tea"));
        await Assert.ThrowsAsync<NotSupportedException>(() => new LanClientCategoryStore(live).ArchiveAsync("drinks"));
        await Assert.ThrowsAsync<NotSupportedException>(() => new LanClientOptionGroupStore(live).SaveAsync(
            new MenuOptionGroup("size", "Cỡ", OptionSelectionMode.Single, 0, 1, 0)));
        await Assert.ThrowsAsync<NotSupportedException>(() => new LanClientComboStore(live).DeleteAsync("combo"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => new LanClientOperationalSettingsStore(live).SetVatRateAsync(0m));
    }

    [Fact]
    public async Task Pinned_draft_bill_routes_authorize_every_request_replay_and_never_fabricate_unknown()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-lan-draft-" + Guid.NewGuid().ToString("N"));
        var database = Path.Combine(root, "pos.db3");
        Directory.CreateDirectory(root);
        try
        {
            var users = new SqliteUserStore(database);
            var shifts = new SqliteWorkSessionStore(database);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await shifts.SaveAsync(new WorkSession("shift", "admin", "admin", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            await new SqliteCategoryStore(database).SaveAsync(new Category("drinks", "Đồ uống"));
            var products = new SqliteProductStore(database);
            await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống", null, true, false, "drinks"));
            await new SqliteSettingsStore(database).SetVatRateAsync(0.08m);
            var bills = new SqliteOpenBillStore(database);
            var license = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "active",
                LicensedModules: [LicenseModules.Sales, LicenseModules.Tables]);
            using var host = new LanServerHost(new LanSessionRegistry(users, shifts, hasher), new Fixed(license), root,
                ["app", "--lan-listen=127.0.0.1", $"--lan-port={FreePort()}"], products: products, draftBills: bills);
            await host.StartAsync();
            using var client = new LanPinnedClient(host.Origin, host.CertificateSha256!);
            var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "ít đá")]);

            Assert.Null(await client.SaveDraftBillAsync(command)); // anonymous
            Assert.True(await client.LoginAsync("admin", "password"));
            Assert.Null(await client.FindDraftBillReceiptAsync(command)); // lookup before commit: unknown, not failure
            var applied = Assert.IsType<LanDraftBillResult>(await client.SaveDraftBillAsync(command));
            Assert.Equal(LanDraftBillOutcome.Applied, applied.Outcome);
            Assert.Equal(40_000m * 1.08m, applied.Total);
            Assert.StartsWith("LAN-", applied.OrderCode);
            var receipt = Assert.IsType<LanDraftBillResult>(await client.FindDraftBillReceiptAsync(command));
            Assert.Equal(LanDraftBillOutcome.Replayed, receipt.Outcome);
            Assert.Equal(applied.BillId, receipt.BillId);
            Assert.Equal(LanDraftBillOutcome.Replayed, (await client.SaveDraftBillAsync(command))!.Outcome);
            Assert.Single(await bills.ActiveAsync());

            // Changed payload under the same immutable id is rejected by exact intent, never replayed as the original.
            var changed = command with { Lines = [new("tea", 3, [], "ít đá")] };
            Assert.Equal(LanDraftBillOutcome.Invalid, (await client.SaveDraftBillAsync(changed))!.Outcome);
            Assert.Null(await client.FindDraftBillReceiptAsync(changed));
            // Client-side validation rejects a combo/forged shape before any request.
            Assert.Null(await client.SaveDraftBillAsync(command with { CommandId = Guid.NewGuid(), Lines = [new("tea", 1, [], "", "combo")] }));
            Assert.Single(await bills.ActiveAsync());

            await client.LogoutAsync();
            Assert.Null(await client.FindDraftBillReceiptAsync(command));
            Assert.Null(await client.SaveDraftBillAsync(command with { CommandId = Guid.NewGuid() }));
            Assert.Single(await bills.ActiveAsync());
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void Production_catalog_composition_never_uses_Server_UI_authorized_store_wrappers()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, ".git"))) root = root.Parent;
        Assert.NotNull(root);
        var source = File.ReadAllText(Path.Combine(root!.FullName, "src", "Pos.App", "MauiProgram.LanServer.cs"));
        var start = source.IndexOf("AddSingleton<ILanSalesCatalogReader>", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var registration = source[start..source.IndexOf("));", start, StringComparison.Ordinal)];
        Assert.Contains("new SqliteLanSalesCatalogReader", registration);
        foreach (var raw in new[] { "SqliteProductStore", "SqliteCategoryStore", "SqliteOptionGroupStore",
            "SqliteProductOptionAssignmentStore", "SqliteComboStore", "SqliteSettingsStore" })
            Assert.Contains($"GetRequiredService<{raw}>", registration);
        foreach (var uiBound in new[] { "IProductStore", "ICategoryStore", "IOptionGroupStore",
            "IProductOptionAssignmentStore", "IComboStore", "ISettingsStore", "AuthSession" })
            Assert.DoesNotContain($"<{uiBound}>", registration);
    }

    [Fact]
    public async Task Catalog_source_does_not_reuse_previous_actor_data_after_revocation_or_rebind()
    {
        var first = new LanSalesCatalogSnapshot([], [], [], [], [], 0.08m,
            new FeatureToggleSettings(), new LoyaltyPolicy(), "first");
        var client = new CatalogClient(first);
        var source = new LanClientSalesCatalogSource(client);
        Assert.Same(first, await source.GetAsync());
        client.Snapshot = null; // bearer revoked/logout/server unavailable: no TTL fallback
        await Assert.ThrowsAsync<InvalidOperationException>(() => source.GetAsync());
        client.Snapshot = first with { Revision = "other-server", VatRate = 0.1m };
        Assert.Equal("other-server", (await source.GetAsync()).Revision);
    }

    [Fact]
    public async Task Every_settings_mutation_and_unprojected_read_is_explicitly_unavailable()
    {
        ISettingsStore settings = new LanClientOperationalSettingsStore(new LanClientSalesCatalogSource(new CatalogClient(null)));
        var setters = typeof(ISettingsStore).GetMethods().Where(method => method.Name.StartsWith("Set", StringComparison.Ordinal));
        foreach (var setter in setters)
        {
            // Null payloads deliberately cannot bypass a missing remote command through interface defaults.
            // Value-type parameters (VAT rate, VAT pricing mode) need a default value; reference payloads stay null.
            var arguments = setter.GetParameters()
                .Select(parameter => parameter.ParameterType.IsValueType ? Activator.CreateInstance(parameter.ParameterType) : null)
                .ToArray();
            var error = await Record.ExceptionAsync(async () =>
            {
                try { await (Task)setter.Invoke(settings, arguments)!; }
                catch (System.Reflection.TargetInvocationException wrapped) when (wrapped.InnerException is not null)
                { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(wrapped.InnerException).Throw(); }
            });
            Assert.True(error is UnauthorizedAccessException or NotSupportedException, $"{setter.Name}: {error?.GetType().Name ?? "false success"}");
        }
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetPaymentSettingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetReceiptInvoiceSettingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetLabelPrinterSettingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetSelfOrderLanSettingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetCloudSyncSettingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetLocalStoreIdentityAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => settings.GetWorkShiftTemplatesAsync());
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class Fixed(LicenseStatus status) : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);
    }

    private sealed class CatalogClient(LanSalesCatalogSnapshot? snapshot) : ILanBusinessClient
    {
        public LanSalesCatalogSnapshot? Snapshot { get; set; } = snapshot;
        public Task<LanSalesCatalogSnapshot?> SalesCatalogAsync(CancellationToken cancellationToken = default) => Task.FromResult(Snapshot);
        public Task<LanWorkspaceSnapshot?> WorkspaceSnapshotAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanWorkspaceEventPage?> WorkspaceEventsAsync(string? epoch, long afterSequence, int limit = 64, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanActiveBillCursorSnapshot?> ActiveBillCursorAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanBillEventPage?> BillEventsAsync(string? epoch, long afterSequence, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanCashPaymentResult?> PayCashAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanCashPaymentResult?> FindCommittedCashPaymentAsync(LanCashPaymentCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanReleasePaymentResult?> ReleasePaymentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanReleasePaymentResult?> FindCommittedReleasePaymentAsync(LanReleasePaymentCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
