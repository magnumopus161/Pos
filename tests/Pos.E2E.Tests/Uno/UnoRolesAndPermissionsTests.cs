using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoRolesAndPermissionsTests
{
    [Test]
    public async Task CashierRole_SeesSalesAndCloseShift_ButHidesAdminAndBackofficeNav()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "cashier1",
                "Thu ngân Một",
                "123456",
                AccessPolicy.CashierRoleId,
                "Thu ngân",
                AccessPolicy.CashierDefaults);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("cashier1", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Bán hàng");
            await app.Ui.WaitForTextAsync("Bill đang mở");
            await app.Ui.WaitForTextAsync("Kết ca");

            // The catalogue must render for a sales-only role: product tiles, not an authorization error.
            await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
            Assert.That(app.Ui.HasText("Attempted to perform an unauthorized operation", exactMatch: false), Is.False,
                "Sales catalogue must load for a cashier without CatalogManage.");

            Assert.That(app.Ui.HasText("Tài khoản", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Cài đặt", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Kho", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Hủy / hoàn tiền", exactMatch: true), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CustomSupervisorRole_SeesReportsMenuAndCorrections_WithoutUsersOrSettings()
    {
        var supervisorClaims = new HashSet<PosPermission>
        {
            PosPermission.SalesAccess,
            PosPermission.SalesCheckout,
            PosPermission.ShiftsClose,
            PosPermission.ReportsOrders,
            PosPermission.ReportsHistory,
            PosPermission.CatalogManage,
            PosPermission.FinancialCorrectionsView,
            PosPermission.FinancialCorrect
        };

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "supervisor",
                "Giám sát Ca",
                "123456",
                "role-supervisor",
                "Giám sát",
                supervisorClaims);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("supervisor", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Đơn hàng");
            await app.Ui.WaitForTextAsync("Quản lý món");
            await app.Ui.WaitForTextAsync("Hủy / hoàn tiền");
            Assert.That(app.Ui.HasText("Tài khoản", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Cài đặt", exactMatch: true), Is.False);

            await app.Ui.NavigateAndAssertAsync("Đơn hàng", "Đơn hàng");
            await app.Ui.NavigateAndAssertAsync("Quản lý món", "Quản lý món");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task KitchenStaffRole_SeesKitchenStation_WithoutReportsOrCashLedger()
    {
        var kitchenClaims = new HashSet<PosPermission>
        {
            PosPermission.SalesAccess,
            PosPermission.ShiftsClose,
            PosPermission.KitchenManage
        };

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "barista",
                "Pha chế Quầy",
                "123456",
                "role-kitchen",
                "Bar / bếp",
                kitchenClaims);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("barista", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Bar / bếp");
            Assert.That(app.Ui.HasText("Báo cáo", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Sổ quỹ", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Cài đặt", exactMatch: true), Is.False);

            await app.Ui.NavigateAndAssertAsync("Bar / bếp", "Bar / bếp");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task FinanceAuditorRole_SeesReportsCashLedgerReconciliationAndEInvoices()
    {
        var financeClaims = new HashSet<PosPermission>
        {
            PosPermission.SalesAccess,
            PosPermission.ShiftsClose,
            PosPermission.ReportsOrders,
            PosPermission.ReportsHistory,
            PosPermission.CashLedgerView,
            PosPermission.PaymentReconciliationView,
            PosPermission.InvoicesManage
        };

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "accountant",
                "Kế toán Quầy",
                "123456",
                "role-accountant",
                "Kế toán",
                financeClaims);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("accountant", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Báo cáo");
            await app.Ui.WaitForTextAsync("Sổ quỹ");
            await app.Ui.WaitForTextAsync("Đối soát thanh toán");
            await app.Ui.WaitForTextAsync("Hóa đơn điện tử");
            Assert.That(app.Ui.HasText("Cài đặt", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Tài khoản", exactMatch: true), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SettingsAndInventoryRole_CanAccessInventoryAndSettingsWithoutUsersManage()
    {
        var opsClaims = new HashSet<PosPermission>
        {
            PosPermission.SalesAccess,
            PosPermission.ShiftsClose,
            PosPermission.SettingsManage,
            PosPermission.DiningManage
        };

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "storeops",
                "Vận hành Kho",
                "123456",
                "role-storeops",
                "Vận hành kho",
                opsClaims);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("storeops", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Kho");
            await app.Ui.WaitForTextAsync("Cài đặt");
            await app.Ui.WaitForTextAsync("Bàn");
            Assert.That(app.Ui.HasText("Tài khoản", exactMatch: true), Is.False);

            await app.Ui.NavigateAndAssertAsync("Kho", "Kho nguyên liệu");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task DeactivatedUserAccount_LoginIsRejectedWithInactiveMessage()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "disableduser",
                "Nhân viên Bị khóa",
                "123456",
                AccessPolicy.CashierRoleId,
                "Thu ngân",
                AccessPolicy.CashierDefaults,
                isActive: false);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("disableduser", "123456", expectSuccess: false);
            await app.Ui.WaitForTextAsync("vô hiệu hóa");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task UserManagement_RolesTabAndSearch_FiltersBuiltInAndCustomRoles()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "lead1",
                "Trưởng ca",
                "123456",
                "role-shift-lead",
                "Trưởng ca",
                AccessPolicy.CashierDefaults);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Tài khoản", "Danh sách tài khoản");
            await app.Ui.ClickByTextAsync("Vai trò & quyền", exactMatch: true);
            await app.Ui.WaitForTextAsync("Trưởng ca");

            var edits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(0, "Trưởng");
            await app.Ui.WaitForTextAsync("Trưởng ca");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task UserManagement_CreateCashierAccountViaDialog_PersistsToSqlite()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Tài khoản", "Thêm tài khoản");
        await app.Ui.ClickByTextAsync("Thêm tài khoản", exactMatch: true);
        await app.Ui.WaitForTextAsync("Lưu tài khoản");

        var edits = app.Ui.GetEdits();
        await app.Ui.SetEditValueAsync(edits.Count - 4, "Nhân viên Mới");
        await app.Ui.SetEditValueAsync(edits.Count - 3, "staff99");
        await app.Ui.SetEditValueAsync(edits.Count - 2, "Pass123!");
        await app.Ui.SetEditValueAsync(edits.Count - 1, "Pass123!");
        await app.Ui.ClickByTextAsync("Lưu tài khoản", exactMatch: true);

        await app.Ui.WaitForTextAsync("Nhân viên Mới");
        var created = await new SqliteUserStore(app.DatabasePath).FindByUsernameAsync("STAFF99");
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.DisplayName, Is.EqualTo("Nhân viên Mới"));
    }

    [Test]
    public async Task LogoutAfterCreatingCashier_AllowsNewCashierSignInAndOpenShift()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "cashier2",
                "Thu ngân Hai",
                "123456",
                AccessPolicy.CashierRoleId,
                "Thu ngân",
                AccessPolicy.CashierDefaults);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Đăng xuất", exactMatch: true);
            await app.Ui.LoginAsync("cashier2", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();
            await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
            Assert.That(app.Ui.HasText("Tài khoản", exactMatch: true), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task UserManagement_RoleClaimReductionOnAssignedRole_RequiresConfirmationStep()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedCustomRoleUserAsync(
                dbPath,
                admin,
                "cashier_edit",
                "Thu ngân Kiểm tra",
                "123456",
                "role-custom-reduce",
                "Thu ngân Mở rộng",
                new HashSet<PosPermission>
                {
                    PosPermission.SalesAccess,
                    PosPermission.SalesCheckout,
                    PosPermission.ShiftsClose,
                    PosPermission.ReportsOrders
                });
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Tài khoản", "Danh sách tài khoản");
            await app.Ui.ClickByTextAsync("Vai trò & quyền", exactMatch: true);
            await app.Ui.WaitForTextAsync("Thu ngân Mở rộng");

            // Check that role shows impact warning inside its edit dialog.
            await app.Ui.ClickByTextAsync("Sửa", exactMatch: true);
            await app.Ui.WaitForTextAsync("Lưu vai trò");
            await app.Ui.ClickByTextAsync("Báo cáo đơn hàng");
            await app.Ui.ClickByTextAsync("Lưu vai trò", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xác nhận và lưu");
            await app.Ui.ClickByTextAsync("Xác nhận và lưu", exactMatch: true);

            await app.Ui.WaitForTextAsync("Thu ngân Mở rộng");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
