using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase3DMvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase3DMvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-phase3d-tests-" + Guid.NewGuid().ToString("N"));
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

    private async Task SeedMenuAndTableAsync()
    {
        var dining = _services.GetRequiredService<SqliteDiningTableStore>();
        await dining.SaveAreaAsync(new DiningArea("area-1", "Tầng 1", 1));
        await dining.SaveTableAsync(new DiningTable("table-1", "area-1", "Bàn 01", Seats: 4));

        var categories = _services.GetRequiredService<SqliteCategoryStore>();
        await categories.SaveAsync(new Category("cat-1", "Cà phê"));
        var products = _services.GetRequiredService<SqliteProductStore>();
        await products.SaveAsync(new Product("prod-1", "Cà phê đen", 35_000m, "Cà phê", categoryId: "cat-1"));
    }

    [Fact]
    public async Task SelfOrdersModel_IssuesQrReceivesGuestOrdersAcceptsRejects_AndRevokes()
    {
        await BootstrapAuthenticatedShiftAsync();
        await SeedMenuAndTableAsync();

        var settings = _services.GetRequiredService<SqliteSettingsStore>();
        await settings.SetSelfOrderLanSettingsAsync(new SelfOrderLanSettings(Port: 18941, PublicUrl: "http://127.0.0.1:18941"));

        using var model = _services.GetRequiredService<SelfOrdersModel>();
        await model.InitializeAsync();
        await model.IssueShopQrAsync();

        var issuedUrl = await model.IssuedUrl.Value();
        Assert.False(string.IsNullOrWhiteSpace(issuedUrl));
        Assert.True(await model.HasIssuedUrl.Value());
        var token = issuedUrl!.Split("/order/")[^1];

        var service = _services.GetRequiredService<SelfOrderService>();
        await service.SubmitAsync(token, new SelfOrderSubmission("qr-k1", [new SelfOrderLineInput("prod-1", 2)], "table-1"));
        await service.SubmitAsync(token, new SelfOrderSubmission("qr-k2", [new SelfOrderLineInput("prod-1", 1)], "table-1"));

        await model.RefreshAsync();
        var requests = await model.Requests.Value();
        Assert.NotNull(requests);
        Assert.Equal(2, requests!.Count);

        var first = requests[0];
        var second = requests[1];

        // Reject first with reason
        await model.BeginRejectAsync(first);
        Assert.True(await model.IsRejectDialogOpen.Value());
        await model.RejectReasonInput.UpdateAsync(_ => "Khách báo hủy món");
        await model.ConfirmRejectAsync();
        Assert.False(await model.IsRejectDialogOpen.Value());
        Assert.False(await model.FeedbackIsError.Value());

        // Accept second into open bill
        await model.AcceptRequestAsync(second);
        Assert.False(await model.FeedbackIsError.Value());

        var afterRequests = await model.Requests.Value();
        Assert.Contains(afterRequests!, r => r.Id == first.Id && r.StatusLabel == "Đã từ chối");
        Assert.Contains(afterRequests!, r => r.Id == second.Id && r.CanOpenBills);

        // Revoke active session
        var sessions = await model.Sessions.Value();
        Assert.NotEmpty(sessions!);
        await model.RevokeSessionAsync(sessions![0]);
        var updatedSessions = await model.Sessions.Value();
        Assert.False(updatedSessions![0].CanRevoke);
        Assert.Equal("Đã thu hồi", updatedSessions[0].StatusLabel);
    }

    [Fact]
    public async Task WaiterDevicesModel_IssuesPairingCodeListsDevice_AndRevokesAccess()
    {
        await BootstrapAuthenticatedShiftAsync();
        await SeedMenuAndTableAsync();

        var settings = _services.GetRequiredService<SqliteSettingsStore>();
        await settings.SetSelfOrderLanSettingsAsync(new SelfOrderLanSettings(Port: 18942, PublicUrl: "http://127.0.0.1:18942"));

        var model = _services.GetRequiredService<WaiterDevicesModel>();
        await model.InitializeAsync();
        await model.IssuePairingAsync();

        var code = await model.IssuedPairCode.Value();
        Assert.False(string.IsNullOrWhiteSpace(code));
        Assert.True(await model.HasIssuedPairing.Value());

        var waiter = _services.GetRequiredService<WaiterOrderingService>();
        await waiter.PairWithQrAsync(code!, "iPad Phục Vụ 01");

        await model.RefreshAsync();
        var devices = await model.Devices.Value();
        Assert.NotNull(devices);
        Assert.Single(devices!);
        Assert.Contains("iPad Phục Vụ 01", devices[0].TitleText);
        Assert.True(devices[0].CanRevoke);

        var audits = await model.AuditEntries.Value();
        Assert.NotEmpty(audits!);

        await model.RevokeDeviceAsync(devices[0]);
        Assert.False(await model.FeedbackIsError.Value());
        var updated = await model.Devices.Value();
        Assert.False(updated![0].CanRevoke);
        Assert.Equal("Đã thu hồi", updated[0].StatusLabel);
    }

    [Fact]
    public async Task ConnectServerModel_ValidatesEndpointsPersistsEnrollment_AndResetsCleanly()
    {
        var enrollment = _services.GetRequiredService<IUnoLanClientEnrollment>();
        var bad = await enrollment.ConfigureAsync("https://8.8.8.8:5443/", new string('A', 64));
        Assert.False(bad.Success);

        using var model = _services.GetRequiredService<ConnectServerModel>();
        await model.LoadEnrollmentStateAsync();
        Assert.False(await model.IsEnrolled.Value());

        await model.EndpointInput.UpdateAsync(_ => "http://192.168.1.50:5443/");
        await model.PairOneTapAsync();
        Assert.False(string.IsNullOrWhiteSpace(await model.EndpointError.Value()));

        var ok = await enrollment.ConfigureAsync("https://192.168.1.50:5443/", new string('B', 64));
        Assert.True(ok.Success);

        await model.LoadEnrollmentStateAsync();
        Assert.True(await model.IsEnrolled.Value());
        Assert.Contains("192.168.1.50:5443", await model.EnrolledSummaryText.Value() ?? string.Empty);

        await model.ResetEnrollmentAsync();
        Assert.False(await model.IsEnrolled.Value());
        Assert.False(await enrollment.IsConfiguredAsync());
    }

    [Fact]
    public async Task GuestOrderPage_ServesCustomizationCartAndStatusPolling()
    {
        await BootstrapAuthenticatedShiftAsync();
        await SeedMenuAndTableAsync();

        var settings = _services.GetRequiredService<SqliteSettingsStore>();
        await settings.SetSelfOrderLanSettingsAsync(new SelfOrderLanSettings(Port: 18942, PublicUrl: "http://127.0.0.1:18942"));

        using var model = _services.GetRequiredService<SelfOrdersModel>();
        await model.InitializeAsync();
        await model.IssueShopQrAsync();
        var issuedUrl = await model.IssuedUrl.Value();
        Assert.False(string.IsNullOrWhiteSpace(issuedUrl));

        using var http = new HttpClient();
        var html = await http.GetStringAsync(issuedUrl);

        Assert.Contains("id=\"searchBox\"", html);
        Assert.Contains("id=\"catBar\"", html);
        Assert.Contains("function openOptModal", html);
        Assert.Contains("function stepCart", html);
        Assert.Contains("function esc(", html);
        Assert.Contains("/api/self-order/requests/", html);
        // The menu is embedded as JSON (non-ASCII is \u-escaped), so assert on the ASCII product id.
        Assert.Contains("prod-1", html);
    }

    [Fact]
    public async Task NavigationCoordinator_ResolvesAllPhase3DLanRoutes()
    {
        var nav = _services.GetRequiredService<NavigationCoordinator>();

        // This fixture is a Local build: it hosts the shop data, so the Client-only join explains itself instead
        // of opening a page that cannot work here (see UnoLanNavigationRoleTests for the Client role).
        NavigationChangedEventArgs? denied = null;
        nav.Navigated += (_, e) => denied = e;
        var unauthConnect = await nav.ResolveAndNavigateAsync("/connect-server");
        Assert.Equal(PosRoute.AccessDenied, unauthConnect);
        Assert.Equal("Máy này là máy chủ LAN", denied?.Title);

        await BootstrapAuthenticatedShiftAsync();
        Assert.Equal(PosRoute.SelfOrders, await nav.ResolveAndNavigateAsync("/self-orders"));
        Assert.Equal(PosRoute.WaiterDevices, await nav.ResolveAndNavigateAsync("/waiter-devices"));
    }
}
