using NUnit.Framework;
using Pos.Core;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Data-driven role matrix: every built-in permission bundle must render exactly the navigation its claims
/// allow and must not expose a back-office entry it cannot use. Each case runs the real desktop app with a
/// seeded custom role, so it also proves the shell does not throw on partially permitted stores.
/// </summary>
[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoRoleMatrixTests
{
    public sealed record RoleCase(
        string Username,
        string DisplayName,
        string RoleName,
        PosPermission[] Claims,
        string[] MustSee,
        string[] MustNotSee);

    private static readonly PosPermission[] SalesOnly =
    [
        PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.ShiftsClose
    ];

    private static readonly PosPermission[] CatalogTeam =
    [
        PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.CatalogManage,
        PosPermission.PromotionsManage, PosPermission.PricingManage
    ];

    private static readonly PosPermission[] BackOfficeFinance =
    [
        PosPermission.SalesAccess, PosPermission.ReportsOrders, PosPermission.ReportsHistory,
        PosPermission.FinancialCorrectionsView, PosPermission.FinancialCorrect,
        PosPermission.CashLedgerView, PosPermission.CashLedgerCreate
    ];

    private static readonly PosPermission[] FloorOperations =
    [
        PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.DiningManage,
        PosPermission.KitchenManage, PosPermission.ReservationsView, PosPermission.ReservationsManage
    ];

    private static readonly PosPermission[] PeopleAndSettings =
    [
        PosPermission.SalesAccess, PosPermission.SettingsManage, PosPermission.UsersManage,
        PosPermission.RolesManage, PosPermission.AttendanceView, PosPermission.ScheduleManage
    ];

    private static readonly PosPermission[] AuditorReadOnly =
    [
        PosPermission.SalesAccess, PosPermission.ReportsOrders, PosPermission.ReportsHistory,
        PosPermission.FinancialCorrectionsView, PosPermission.CashLedgerView,
        PosPermission.PaymentReconciliationView
    ];

    private static IEnumerable<TestCaseData> Cases()
    {
        yield return new TestCaseData(new RoleCase(
            "role-sales-only", "Bán hàng", "Thu ngân ca bán",
            SalesOnly,
            ["Bán hàng", "Bill đang mở", "Kết ca"],
            ["Cài đặt", "Tài khoản", "Quản lý món", "Kho", "Sổ quỹ", "Hủy / hoàn tiền", "Nhân sự", "Sao lưu dữ liệu"]))
            .SetName("RoleMatrix_SalesOnly_ShowsSellingSurfacesOnly");

        yield return new TestCaseData(new RoleCase(
            "role-catalog", "Quản lý thực đơn", "Quản trị thực đơn",
            CatalogTeam,
            ["Bán hàng", "Quản lý món", "Khuyến mãi", "Bảng giá"],
            ["Tài khoản", "Nhân sự", "Hủy / hoàn tiền", "Sao lưu dữ liệu"]))
            .SetName("RoleMatrix_CatalogTeam_ShowsMenuPromotionPricingButNoPeopleAdmin");

        yield return new TestCaseData(new RoleCase(
            "role-finance", "Kế toán", "Kế toán cửa hàng",
            BackOfficeFinance,
            ["Bán hàng", "Đơn hàng", "Lịch sử", "Hủy / hoàn tiền", "Sổ quỹ"],
            ["Tài khoản", "Cài đặt", "Quản lý món", "Nhân sự"]))
            .SetName("RoleMatrix_BackOfficeFinance_ShowsCorrectionsHistoryAndCashLedger");

        yield return new TestCaseData(new RoleCase(
            "role-floor", "Điều phối sàn", "Điều phối",
            FloorOperations,
            ["Bán hàng", "Bàn", "Bar / bếp", "Đặt bàn"],
            ["Tài khoản", "Cài đặt", "Sổ quỹ", "Hủy / hoàn tiền", "Sao lưu dữ liệu"]))
            .SetName("RoleMatrix_FloorOperations_ShowsTablesKitchenAndReservations");

        yield return new TestCaseData(new RoleCase(
            "role-people", "Quản trị nhân sự", "Quản trị vận hành",
            PeopleAndSettings,
            ["Bán hàng", "Nhân sự", "Cài đặt", "Tài khoản"],
            ["Hủy / hoàn tiền", "Sao lưu dữ liệu", "Nhập dữ liệu"]))
            .SetName("RoleMatrix_PeopleAndSettings_ShowsWorkforceAndAdministration");

        yield return new TestCaseData(new RoleCase(
            "role-auditor", "Kiểm toán", "Kiểm toán viên",
            AuditorReadOnly,
            ["Bán hàng", "Đơn hàng", "Lịch sử", "Hủy / hoàn tiền", "Sổ quỹ", "Đối soát thanh toán"],
            ["Tài khoản", "Cài đặt", "Quản lý món", "Sao lưu dữ liệu", "Nhập dữ liệu"]))
            .SetName("RoleMatrix_AuditorReadOnly_ShowsReportingWithoutAnyWriteAdmin");
    }

    [TestCaseSource(nameof(Cases))]
    public async Task RoleMatrix_MatchesDeclaredClaims(RoleCase roleCase)
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                roleCase.Username,
                roleCase.DisplayName,
                "123456",
                "role-" + roleCase.Username,
                roleCase.RoleName,
                roleCase.Claims.ToHashSet());
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync(roleCase.Username, "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            foreach (var expected in roleCase.MustSee)
            {
                await app.Ui.WaitForTextAsync(expected, 12_000);
            }

            Assert.That(
                app.Ui.HasText("Attempted to perform an unauthorized operation", exactMatch: false),
                Is.False,
                $"Role '{roleCase.RoleName}' hit an authorization failure on its home surface.");

            foreach (var forbidden in roleCase.MustNotSee)
            {
                Assert.That(
                    app.Ui.HasText(forbidden, exactMatch: true),
                    Is.False,
                    $"Role '{roleCase.RoleName}' must not see '{forbidden}'.");
            }
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
