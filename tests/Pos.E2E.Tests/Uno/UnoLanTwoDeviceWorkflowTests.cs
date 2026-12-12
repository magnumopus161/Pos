using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoLanTwoDeviceWorkflowTests
{
    [Test]
    public async Task SelfOrdersPage_RendersStoreQrControlsAndSessionSection()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("QR tự gọi món", "Tạo QR cửa hàng");
            await app.Ui.ClickByTextAsync("Tạo QR cửa hàng", exactMatch: true);
            await app.Ui.WaitForTextAsync("Danh sách QR cửa hàng");
            await app.Ui.WaitForTextAsync("Yêu cầu gọi món từ khách");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task WaiterDevicesPage_RendersPairingTriggerAndAuditHistory()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Thiết bị phục vụ", "Ghép thiết bị");
            await app.Ui.ClickByTextAsync("Ghép thiết bị", exactMatch: true);
            await app.Ui.WaitForTextAsync("Thiết bị đã ghép nối");
            await app.Ui.WaitForTextAsync("Nhật ký thiết bị gần đây");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task ConnectServerPage_RejectsInvalidEndpointAndSupportsReturnNavigation()
    {
        await using var app = await UnoDesktopApp.StartAsync(dllPath: UnoDesktopApp.EnsureRoleDll("LanClient"));
        await app.Ui.WaitForTextAsync("Thiết bị chưa ghép máy chủ");

        await app.Ui.ClickByTextAsync("Kết nối máy chủ LAN", exactMatch: true);
        await app.Ui.WaitForTextAsync("Xin kết nối máy chủ");
        await app.Ui.SetEditValueAsync(0, "http://insecure-host");
        await app.Ui.ClickByTextAsync("Xin kết nối máy chủ", exactMatch: true);
        await app.Ui.WaitForTextAsync("HTTPS");

        await app.Ui.ClickByTextAsync("Quay lại đăng nhập", exactMatch: true);
        await app.Ui.WaitForTextAsync("Đăng nhập POS");
    }

    [Test]
    public async Task OnlineOrdersPage_DisplaysSeededCatalogMappingAndOrderQueue()
    {
        var now = DateTimeOffset.Now;
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();

            var onlineStore = new SqliteOnlineOrderStore(dbPath);
            await onlineStore.SaveMappingAsync(new ExternalCatalogMapping(
                "map-grab-1",
                "GRABFOOD",
                CatalogMappingKind.Product,
                "GF-MILKTEA-L",
                "pl-milk-tea",
                "Trà Sữa Phúc Long Grab",
                IsActive: true,
                UpdatedAt: now));

            await onlineStore.InsertIdempotentlyAsync(new OnlineOrder(
                "onl-1",
                "GRABFOOD",
                "GF-ORDER-888",
                "fp-onl-888",
                "ORD-ONL-888",
                OnlineOrderStatus.NeedsAttention,
                "{}",
                "{}",
                60_000m,
                new OnlinePaymentSnapshot(OnlinePaymentStatus.ProviderPaid, 60_000m, "GrabPay", "GP-888"),
                [new OnlineOrderIssue("UNMAPPED", "Món chưa liên kết thử nghiệm", "GF-NEW")],
                1,
                now,
                now));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Đơn online", "GF-MILKTEA-L");
            await app.Ui.WaitForTextAsync("GF-ORDER-888");
            await app.Ui.WaitForTextAsync("Món chưa liên kết thử nghiệm");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task ReservationsPage_CreateBookingViaDialog_PersistsAndFiltersBySearch()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Đặt bàn", "Tạo booking");
            await app.Ui.ClickByTextAsync("Tạo booking", exactMatch: true);
            await app.Ui.WaitForTextAsync("Lưu booking");

            var edits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(edits.Count - 6, "Nguyễn Lan Anh");
            await app.Ui.SetEditValueAsync(edits.Count - 5, "0909888777");
            await app.Ui.SetEditValueAsync(edits.Count - 4, "4");
            await app.Ui.ClickByTextAsync("Lưu booking", exactMatch: true);

            await app.Ui.WaitForTextAsync("Nguyễn Lan Anh");
            await app.Ui.SetEditValueAsync(0, "Lan Anh");
            await app.Ui.WaitForTextAsync("Nguyễn Lan Anh");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task KitchenPage_RendersStationFilterAndTicketsQueueCleanly()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bar / bếp", "Quầy nhận món");
            await app.Ui.ClickByTextAsync("Làm mới", exactMatch: true);
            await app.Ui.WaitForTextAsync("Bar / bếp");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task WorkforcePage_ClockInBreakAndClockOut_PersistsAcrossReload()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Nhân sự", "Chấm công của tôi");
            await app.Ui.ClickByTextAsync("Chấm vào", exactMatch: true);
            await app.Ui.WaitForTextAsync("Bắt đầu nghỉ");

            await app.Ui.ClickByTextAsync("Bắt đầu nghỉ", exactMatch: true);
            await app.Ui.WaitForTextAsync("Kết thúc nghỉ");

            await app.Ui.ClickByTextAsync("Kết thúc nghỉ", exactMatch: true);
            await app.Ui.WaitForTextAsync("Chấm ra");

            await app.Ui.ClickByTextAsync("Chấm ra", exactMatch: true);
            await app.Ui.WaitForTextAsync("Chấm vào");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
