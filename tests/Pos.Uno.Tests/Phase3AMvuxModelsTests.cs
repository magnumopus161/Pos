using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase3AMvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase3AMvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-phase3a-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        var collection = new ServiceCollection();
        collection.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: _tempDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: []));
        _services = collection.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync().ConfigureAwait(false);
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore locked SQLite cleanup race on Windows teardown.
        }
    }

    private async Task BootstrapAuthenticatedShiftAsync(long openingCash = 500_000)
    {
        var auth = _services.GetRequiredService<IPosSession>();
        await auth.SetupAdministratorAsync("Admin", "admin", "Pass@123");
        await auth.LoginAsync("admin", "Pass@123");
        await auth.OpenShiftAsync(WorkShift.Morning, openingCash);
    }

    [Fact]
    public async Task MenuManagementModel_ManagesCategoriesProductsOptions_AndFilters()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<MenuManagementModel>();
        await model.InitializeAsync();

        var catRes = await model.SaveCategoryAsync(string.Empty, "Cà phê", true);
        Assert.True(catRes.Success);
        var catChoices = await model.ActiveCategoryChoices.Value();
        // The catalogue seeds demo categories, so the created one is appended rather than being the only entry.
        Assert.Contains(catChoices!, choice => choice.Label == "Cà phê");
        var catId = catChoices!.Single(choice => choice.Label == "Cà phê").Id;

        var prodRes = await model.SaveProductAsync(string.Empty, "Bạc xỉu", "35000", catId, true, []);
        Assert.True(prodRes.Success);
        // The demo catalogue seeds eight drinks, so the count is those plus the new one.
        Assert.Equal(9, await model.FilteredProductCount.Value());

        var products = await model.PagedProducts.Value();
        var prodId = products!.Single(item => item.Name == "Bạc xỉu").Id;

        await model.SetProductAvailableAsync(prodId, false);
        await model.SetStatusFilterAsync("unavailable");
        Assert.Equal(1, await model.FilteredProductCount.Value());
        await model.ClearFiltersAsync();

        var optGroup = new MenuOptionGroup(
            string.Empty,
            "Size",
            OptionSelectionMode.Single,
            1,
            1,
            0,
            true,
            false,
            [new MenuOptionValue(Guid.NewGuid().ToString("N"), "M", 0m, 0, true, false, true)]);
        var optRes = await model.SaveOptionGroupAsync(optGroup);
        Assert.True(optRes.Success);

        var savedGroups = _services.GetRequiredService<MenuManagementModel>();
        await savedGroups.InitializeAsync();
        var groupId = savedGroups.GetAvailableOptionGroups()[0].Id;

        var bulkRes = await model.ApplyBulkOptionsAsync(
            [prodId],
            [groupId],
            new Dictionary<string, bool> { [groupId] = true },
            remove: false);
        Assert.True(bulkRes.Success);
        Assert.Single(model.GetAssignmentsForProduct(prodId));
    }

    [Fact]
    public async Task DiningManagementModel_ManagesAreasAndTablesLifecycle()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<DiningManagementModel>();
        await model.InitializeAsync();

        await model.AddAreaAsync("Sân vườn");
        var areas = await model.Areas.Value();
        Assert.Single(areas!);
        var areaId = areas![0].Id;

        await model.SaveAreaAsync(areaId, "Tầng trệt");
        areas = await model.Areas.Value();
        Assert.Equal("Tầng trệt", areas![0].Name);

        await model.AddTableAsync(areaId, "Bàn 01", "4");
        Assert.Equal(1, await model.FilteredTableCount.Value());

        var tableId = (await model.PagedTables.Value())![0].Id;
        await model.SaveTableAsync(tableId, areaId, "Bàn VIP 01", "6", DiningTableStatus.Occupied);
        var updatedTable = (await model.PagedTables.Value())![0];
        Assert.Equal("Bàn VIP 01", updatedTable.Name);
        Assert.Equal(6, updatedTable.Seats);
        Assert.Equal(DiningTableStatus.Occupied, updatedTable.Status);

        // Archiving refuses a table that still serves a bill, so put it back to Available first.
        await model.SaveTableAsync(tableId, areaId, "Bàn VIP 01", "6", DiningTableStatus.Available);
        await model.ArchiveTableAsync(tableId);
        await model.SetStatusFilterAsync("archived");
        Assert.Equal(1, await model.FilteredTableCount.Value());

        await model.RestoreTableAsync(tableId);
        await model.ClearTableFiltersAsync();
        Assert.False((await model.PagedTables.Value())![0].IsArchived);
    }

    [Fact]
    public async Task KitchenModel_LoadsTickets_AdvancesLineProgress_AndResendsReprint()
    {
        await BootstrapAuthenticatedShiftAsync();
        var auth = _services.GetRequiredService<IPosSession>();
        var kitchenModel = _services.GetRequiredService<KitchenModel>();
        await kitchenModel.InitializeAsync();

        await kitchenModel.SaveStationAsync(string.Empty, "Quầy Pha Chế", "Cà phê", isDefault: true);

        var cart = _services.GetRequiredService<CartMvuxBridge>();
        cart.AddProduct(new Product("p-1", "Americano", 35_000m, "Cà phê"));
        var dispatch = _services.GetRequiredService<KitchenTicketDispatchService>();
        var orders = _services.GetRequiredService<IOrderStore>();
        var code = await orders.NextCodeAsync();
        await dispatch.SendChangesAsync(cart.Cart, code, auth.User!.Id, auth.WorkSession?.Id);

        await kitchenModel.ReloadAsync();
        Assert.True(await kitchenModel.HasVisibleTickets.Value());
        var tickets = await kitchenModel.VisibleTickets.Value();
        var firstTicket = tickets![0];
        var firstLine = firstTicket.Lines[0];
        Assert.Equal(PreparationLineStatus.Sent, firstLine.Status);

        await kitchenModel.AdvanceLineAsync(firstTicket.Id, firstLine.LineId, PreparationLineStatus.InProgress);
        tickets = await kitchenModel.VisibleTickets.Value();
        Assert.Equal(PreparationLineStatus.InProgress, tickets![0].Lines[0].Status);

        await kitchenModel.ResendTicketAsync(firstTicket.Id);
        tickets = await kitchenModel.VisibleTickets.Value();
        Assert.Equal(2, tickets!.Count);
    }

    [Fact]
    public async Task ReservationsModel_CreatesConfirmsChecksIn_AndTransitionsWaitlist()
    {
        await BootstrapAuthenticatedShiftAsync();
        var dining = _services.GetRequiredService<IDiningTableStore>();
        var area = DiningArea.Create("Tầng 1");
        await dining.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 02", seats: 4);
        await dining.SaveTableAsync(table);

        var model = _services.GetRequiredService<ReservationsModel>();
        await model.InitializeAsync();

        var today = DateOnly.FromDateTime(DateTime.Now);
        var err = await model.SaveReservationAsync(
            string.Empty,
            ReservationKind.Booking,
            today,
            "18:00",
            "20:00",
            "4",
            "Nguyễn Văn A",
            "0901234567",
            ReservationSource.Phone,
            area.Id,
            table.Id,
            "Bàn gần cửa sổ",
            false,
            string.Empty);
        Assert.Equal(string.Empty, err);

        var items = await model.Items.Value();
        Assert.Single(items!);
        var id = items![0].Id;

        await model.TransitionStatusAsync(id, ReservationStatus.Confirmed, string.Empty);
        await model.TransitionStatusAsync(id, ReservationStatus.Arrived, string.Empty);

        var checkInErr = await model.CheckInToTableAsync(id, table.Id);
        Assert.Equal(string.Empty, checkInErr);

        var cartBridge = _services.GetRequiredService<CartMvuxBridge>();
        Assert.NotNull(cartBridge.Cart.Reservation);
        Assert.Equal(table.Id, cartBridge.Cart.DiningTable?.TableId);

        cartBridge.Clear();
        var err2 = await model.SaveReservationAsync(
            string.Empty,
            ReservationKind.Waitlist,
            today,
            "19:00",
            "21:00",
            "2",
            "Trần Thị B",
            "0909888777",
            ReservationSource.WalkIn,
            string.Empty,
            string.Empty,
            string.Empty,
            false,
            string.Empty);
        Assert.Equal(string.Empty, err2);
    }

    [Fact]
    public async Task DailyRevenueReportModel_ComputesMetrics_AndExportsCsv()
    {
        await BootstrapAuthenticatedShiftAsync();
        var auth = _services.GetRequiredService<IPosSession>();
        var orders = _services.GetRequiredService<IOrderStore>();

        var c = new Cart();
        c.SetVatRate(0m); // net revenue assertion below is the subtotal; shop VAT is covered by the VAT tests
        c.Add(new Product("prod-1", "Latte Nóng", 45_000m, "Cà phê"));
        var order = Order.From(c, await orders.NextCodeAsync(), DateTimeOffset.Now, PaymentMethod.Cash, 50_000m,
            cashier: auth.User, workSession: auth.WorkSession);
        await orders.SaveAsync(order);

        var model = _services.GetRequiredService<DailyRevenueReportModel>();
        await model.InitializeAsync();

        Assert.True(await model.HasReport.Value());
        Assert.Equal("1", await model.OrderCountText.Value());
        Assert.Equal(Money.Format(45_000m), await model.NetRevenueFormatted.Value());

        var csv = model.BuildCsvContent();
        Assert.Contains("Báo cáo doanh thu cuối ngày", csv);
        Assert.Contains("Latte Nóng", csv);
    }

    [Fact]
    public async Task UserManagementModel_CreatesRole_AndUserAccount_WithValidation()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<UserManagementModel>();
        await model.InitializeAsync();

        var roleResult = await model.SaveRoleAsync(
            string.Empty,
            "Thu ngân ca tối",
            "Bán hàng ca tối",
            true,
            new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout },
            false);
        Assert.True(roleResult.Success);

        var roles = await model.Roles.Value();
        var createdRole = roles!.First(r => r.Name == "Thu ngân ca tối");

        // Mismatched confirmation returns field-local ConfirmPasswordError
        var badUser = await model.SaveUserAsync(string.Empty, "Nhân viên B", "nhanvienb", "Pass@1234", "Pass@9999", createdRole.Id, true);
        Assert.False(badUser.Success);
        Assert.False(string.IsNullOrWhiteSpace(badUser.ConfirmPasswordError));

        var goodUser = await model.SaveUserAsync(string.Empty, "Nhân viên B", "nhanvienb", "Pass@1234", "Pass@1234", createdRole.Id, true);
        Assert.True(goodUser.Success);

        var users = await model.Users.Value();
        Assert.Contains(users!, u => u.Username == "nhanvienb");
    }
}
