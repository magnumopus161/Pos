using System.Data;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoProductOptionsAndCombosTests
{
    [Test]
    public async Task MenuManagement_DisplaysOptionGroupsAndCombosTabs()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-size",
                "Kích cỡ ly",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                Values:
                [
                    new MenuOptionValue("val-m", "Size M", 0m, 0, IsDefault: true),
                    new MenuOptionValue("val-l", "Size L", 10_000m, 1)
                ]));
            await new SqliteComboStore(dbPath).SaveAsync(new ComboProduct(
                "combo-morning",
                "Combo Trà Sáng",
                89_000m,
                0,
                Slots:
                [
                    new ComboSlot("slot-drink", "Đồ uống chính", 1, 0, EligibleProductIds: ["pl-milk-tea"])
                ]));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Quản lý món", "Quản lý món");
            await app.Ui.ClickByTextAsync("Nhóm tùy chọn", exactMatch: true);
            await app.Ui.WaitForTextAsync("Kích cỡ ly");
            await app.Ui.WaitForTextAsync("Size L");

            await app.Ui.ClickByTextAsync("Combo", exactMatch: true);
            await app.Ui.WaitForTextAsync("Combo Trà Sáng");
            await app.Ui.WaitForTextAsync("Đổi bán/tạm ngừng");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SingleSelectOption_AppliesSurchargeToModalAndCartTotal()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-size",
                "Kích cỡ ly",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                Values:
                [
                    new MenuOptionValue("val-m", "Size M", 0m, 0, IsDefault: true),
                    new MenuOptionValue("val-l", "Size L", 10_000m, 1)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-jasmine-milk-tea",
                [new ProductOptionAssignment("pl-jasmine-milk-tea", "opt-size", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("Kích cỡ ly");
            await app.Ui.ClickByTextAsync("Size L");
            await app.Ui.WaitForTextAsync("Thêm vào giỏ · 65.000");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");

            await app.Ui.WaitForTextAsync("Size L");
            await app.Ui.WaitForTextAsync("65.000");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task MultipleSelectTopping_MinimumNotMet_ShowsValidationAndBlocksSubmit()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-topping",
                "Topping bắt buộc",
                OptionSelectionMode.Multiple,
                MinSelections: 1,
                MaxSelections: 2,
                SortOrder: 0,
                Values:
                [
                    new MenuOptionValue("top-pearl", "Trân châu đen", 8_000m, 0),
                    new MenuOptionValue("top-jelly", "Thạch dừa", 7_000m, 1),
                    new MenuOptionValue("top-cheese", "Kem cheese", 12_000m, 2)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-jasmine-milk-tea",
                [new ProductOptionAssignment("pl-jasmine-milk-tea", "opt-topping", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("Topping bắt buộc");

            // Submitting with 0 selected toppings violates MinSelections=1.
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");
            await app.Ui.WaitForTextAsync("yêu cầu chọn từ 1 đến 2");

            // Select 1 topping and verify modal now closes into cart.
            await app.Ui.ClickByTextAsync("Trân châu đen");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");
            await app.Ui.WaitForTextAsync("63.000");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task MultipleSelectTopping_ExceedingMaximum_BlocksSubmitUntilUnchecked()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-topping-max",
                "Topping giới hạn",
                OptionSelectionMode.Multiple,
                MinSelections: 0,
                MaxSelections: 1,
                SortOrder: 0,
                Values:
                [
                    new MenuOptionValue("top-a", "Hạt thủy tinh", 5_000m, 0),
                    new MenuOptionValue("top-b", "Pudding trứng", 9_000m, 1)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-black-milk-tea",
                [new ProductOptionAssignment("pl-black-milk-tea", "opt-topping-max", 0, IsRequired: false)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Hồng Trà Sữa");
            await app.Ui.WaitForTextAsync("Topping giới hạn");
            await app.Ui.ClickByTextAsync("Hạt thủy tinh");
            await app.Ui.ClickByTextAsync("Pudding trứng");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");

            await app.Ui.WaitForTextAsync("yêu cầu chọn từ 0 đến 1");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task OptionModal_ItemNoteAndQuantityStepper_AppearInCartAndCheckout()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-ice",
                "Lượng đá",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                Values:
                [
                    new MenuOptionValue("ice-norm", "Đá vừa", 0m, 0, IsDefault: true),
                    new MenuOptionValue("ice-less", "Ít đá", 0m, 1)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-milk-tea",
                [new ProductOptionAssignment("pl-milk-tea", "opt-ice", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Trà Sữa Phúc Long");
            await app.Ui.WaitForTextAsync("Lượng đá");
            await app.Ui.ClickByTextAsync("Ít đá");

            // Modal note TextBox is appended after main screen search box (last Edit control).
            var edits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(edits.Count - 1, "Không trân châu");
            await app.Ui.ClickByTextAsync("+", exactMatch: true);
            await app.Ui.WaitForTextAsync("Thêm vào giỏ · 120.000");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");

            await app.Ui.WaitForTextAsync("Không trân châu");
            await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
            await app.Ui.WaitForTextAsync("Chi tiết đơn hàng");
            await app.Ui.WaitForTextAsync("Ít đá");
            await app.Ui.WaitForTextAsync("Không trân châu");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SameProductWithDifferentOptions_CreatesDistinctCartLines()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-sugar",
                "Độ ngọt",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                Values:
                [
                    new MenuOptionValue("sug-100", "100% đường", 0m, 0, IsDefault: true),
                    new MenuOptionValue("sug-50", "50% đường", 0m, 1)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-jasmine-milk-tea",
                [new ProductOptionAssignment("pl-jasmine-milk-tea", "opt-sugar", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            // First unit: 100% sugar.
            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("Độ ngọt");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");
            await app.Ui.WaitForTextAsync("100% đường");

            // Second unit: 50% sugar.
            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("Độ ngọt");
            await app.Ui.ClickByTextAsync("50% đường");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");

            await app.Ui.WaitForTextAsync("50% đường");
            await app.Ui.WaitForTextAsync("110.000");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task MenuManagement_ComboAvailabilityToggle_PersistsToSqlite()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteComboStore(dbPath).SaveAsync(new ComboProduct(
                "combo-duo",
                "Combo Đôi Phúc Long",
                105_000m,
                0,
                IsAvailable: true,
                Slots:
                [
                    new ComboSlot("slot-1", "Món nước", 2, 0, EligibleProductIds: ["pl-milk-tea", "pl-jasmine-milk-tea"])
                ]));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Quản lý món", "Quản lý món");
            await app.Ui.ClickByTextAsync("Combo", exactMatch: true);
            await app.Ui.WaitForTextAsync("Combo Đôi Phúc Long");
            await app.Ui.WaitForTextAsync("Đang bán");

            await app.Ui.ClickByTextAsync("Đổi bán/tạm ngừng", exactMatch: true);
            await app.Ui.WaitForTextAsync("Ngừng bán");

            var combo = (await new SqliteComboStore(app.DatabasePath).AllAsync()).Single(c => c.Id == "combo-duo");
            Assert.That(combo.IsAvailable, Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task ArchivedOrUnavailableOptionGroup_DoesNotPromptOnSalesScreen()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-hidden",
                "Nhóm Tạm Ngừng",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                IsAvailable: false,
                IsArchived: false,
                Values: [new MenuOptionValue("val-x", "Tùy chọn ẩn", 5_000m, 0)]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-jasmine-milk-tea",
                [new ProductOptionAssignment("pl-jasmine-milk-tea", "opt-hidden", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("55.000");
            Assert.That(app.Ui.HasText("Nhóm Tạm Ngừng"), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CheckoutWithSelectedOptions_PersistsOptionMetadataInSqliteOrder()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            // This case asserts option pricing (55.000 + 15.000), so pin VAT to 0 explicitly.
            await new SqliteSettingsStore(dbPath).SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive);
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-cheese",
                "Kem phủ",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                Values:
                [
                    new MenuOptionValue("c-none", "Không kem", 0m, 0, IsDefault: true),
                    new MenuOptionValue("c-mac", "Macchiato", 15_000m, 1)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-jasmine-milk-tea",
                [new ProductOptionAssignment("pl-jasmine-milk-tea", "opt-cheese", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("Kem phủ");
            await app.Ui.ClickByTextAsync("Macchiato");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");
            await app.Ui.CompleteCashCheckoutExactAsync();

            var todayOrders = await new SqliteOrderStore(app.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
            Assert.That(todayOrders, Has.Count.EqualTo(1));
            Assert.That(todayOrders[0].Total, Is.EqualTo(70_000m));
            Assert.That(todayOrders[0].Items[0].Options.Any(o => o.ValueLabel == "Macchiato" && o.PriceAdjustment == 15_000m), Is.True);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task SavedOpenBillWithOptions_SurvivesAppRestartAndRestoresOptions()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            await new SqliteOptionGroupStore(dbPath).SaveAsync(new MenuOptionGroup(
                "opt-restart",
                "Đá viên",
                OptionSelectionMode.Single,
                1,
                1,
                0,
                Values:
                [
                    new MenuOptionValue("r-norm", "Đá bình thường", 0m, 0, IsDefault: true),
                    new MenuOptionValue("r-sep", "Đá riêng", 2_000m, 1)
                ]));
            await new SqliteProductOptionAssignmentStore(dbPath).SaveForProductAsync(
                "pl-jasmine-milk-tea",
                [new ProductOptionAssignment("pl-jasmine-milk-tea", "opt-restart", 0, IsRequired: true)]);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.ClickByTextAsync("Trà Sữa Lài");
            await app.Ui.WaitForTextAsync("Đá viên");
            await app.Ui.ClickByTextAsync("Đá riêng");
            await app.Ui.ClickByTextAsync("Thêm vào giỏ");
            await app.Ui.ClickByTextAsync("Lưu bill", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đã lưu bill");

            await using var restarted = await app.RestartAsync();
            await restarted.Ui.LoginAsync("admin", "123456");
            await restarted.Ui.OpenShiftIfPromptedAsync();

            await restarted.Ui.NavigateAndAssertAsync("Bill đang mở", "Danh sách bill");
            await restarted.Ui.ClickByTextAsync("Chọn", exactMatch: true);
            await restarted.Ui.ClickByTextAsync("Mở bill / Thanh toán");
            await restarted.Ui.WaitForTextAsync("Đơn hàng hiện tại");
            await restarted.Ui.WaitForTextAsync("Đá riêng");
            await restarted.Ui.WaitForTextAsync("57.000");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
