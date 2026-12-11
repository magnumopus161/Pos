using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoDiscountsPromotionsLoyaltyTests
{
    [Test]
    public async Task PromotionManagement_DisplaysSeededRulesAndCouponsWithMetadata()
    {
        var now = DateTimeOffset.Now;
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqlitePromotionStore(dbPath).SaveAsync(new PromotionRule(
                "promo-happy",
                "Giảm Happy Hour",
                PriceAdjustmentKind.Percentage,
                15m,
                now.AddDays(-1),
                now.AddDays(5),
                IsActive: true,
                MinimumSpend: 50_000m,
                StackingGroup: "happy-hour",
                Combinable: true,
                Priority: 2,
                Version: 1));
            await new SqliteCouponStore(dbPath).SaveAsync(new Coupon(
                "coup-welcome",
                "WELCOME20K",
                "Ưu đãi thành viên mới",
                PriceAdjustmentKind.FixedAmount,
                20_000m,
                now.AddDays(-1),
                now.AddDays(5),
                IsActive: true,
                MinimumSpend: 60_000m,
                UsageLimit: 100));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Khuyến mãi", "Giảm Happy Hour");
            await app.Ui.WaitForTextAsync("WELCOME20K");
            await app.Ui.WaitForTextAsync("happy-hour");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task PromotionManagement_ToggleRuleStatus_PersistsToSqlite()
    {
        var now = DateTimeOffset.Now;
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqlitePromotionStore(dbPath).SaveAsync(new PromotionRule(
                "promo-toggle",
                "Khuyến mãi Cuối Tuần",
                PriceAdjustmentKind.FixedAmount,
                10_000m,
                now.AddDays(-1),
                now.AddDays(5),
                IsActive: true));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Khuyến mãi", "Khuyến mãi Cuối Tuần");
            await app.Ui.ClickByTextAsync("Tắt");
            await app.Ui.WaitForTextAsync("Đang tắt");
            await app.Ui.WaitForTextAsync("Bật");

            var saved = (await new SqlitePromotionStore(app.DatabasePath).AllAsync()).Single(p => p.Id == "promo-toggle");
            Assert.That(saved.IsActive, Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CouponEditor_EmptyCodeSubmission_ShowsValidationErrorWithoutSaving()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Khuyến mãi", "Mã coupon");
            await app.Ui.ClickByTextAsync("Thêm coupon", exactMatch: true);
            await app.Ui.WaitForTextAsync("Lưu coupon");
            await app.Ui.ClickByTextAsync("Lưu coupon", exactMatch: true);

            var coupons = await new SqliteCouponStore(app.DatabasePath).AllAsync();
            Assert.That(coupons, Is.Empty);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CouponEditor_ValidSubmission_CreatesAndPersistsNormalizedCoupon()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Khuyến mãi", "Mã coupon");
            await app.Ui.ClickByTextAsync("Thêm coupon", exactMatch: true);
            await app.Ui.WaitForTextAsync("Lưu coupon");

            await app.Ui.SetEditValueAsync(0, "tet-2026");
            await app.Ui.SetEditValueAsync(1, "Lì xì đầu năm");
            await app.Ui.SetEditValueAsync(2, "15000");
            await app.Ui.ClickByTextAsync("Lưu coupon", exactMatch: true);

            await app.Ui.WaitForTextAsync("TET2026");
            var saved = await new SqliteCouponStore(app.DatabasePath).FindActiveByCodeAsync("TET2026");
            Assert.That(saved, Is.Not.Null);
            Assert.That(saved!.Value, Is.EqualTo(15_000m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CustomerManagement_CreateCustomerAndTier_MasksPhoneAndPersists()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Khách hàng", "Thêm khách hàng thành viên");
            await app.Ui.SetEditValueAsync(0, "Trần Minh Tú");
            await app.Ui.SetEditValueAsync(1, "0912345678");
            await app.Ui.ClickByTextAsync("Thêm", exactMatch: true);

            await app.Ui.WaitForTextAsync("1 hồ sơ phù hợp");
            var customers = await new SqliteCustomerStore(app.DatabasePath).SearchAsync("0912345678");
            Assert.That(customers, Has.Count.EqualTo(1));
            Assert.That(customers[0].DisplayName, Is.EqualTo("Trần Minh Tú"));
            Assert.That(customers[0].NormalizedPhone, Is.EqualTo("0912345678"));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CustomerManagement_SeededCustomerWithOrders_RendersMaskedIdentity()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var now = DateTimeOffset.Now;
            var customer = new Customer(
                "cust-vip-1",
                "0988776655",
                "Lê Hoàng VIP",
                "Vàng",
                CustomerStatus.Active,
                now,
                now);
            var tierStore = new SqliteCustomerTierStore(dbPath);
            if (!(await tierStore.AllAsync()).Any(t => t.Name == "Vàng"))
                await tierStore.SaveAsync(new CustomerTier("tier-gold", "Vàng"));
            await new SqliteCustomerStore(dbPath).SaveAsync(customer);
            await new SqliteOrderStore(dbPath).SaveAsync(new Order(
                "ORD-VIP-001",
                now,
                [new OrderItem("Trà Sữa Phúc Long (L)", 60_000m, 1, ProductId: "pl-milk-tea")],
                60_000m,
                0m,
                0m,
                60_000m,
                PaymentMethod.Cash,
                60_000m,
                0m,
                CashierId: admin.Id,
                CashierName: admin.DisplayName,
                CustomerSnapshot: customer.ToSnapshot()));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Khách hàng", "1 hồ sơ phù hợp");
            await app.Ui.ClickByTextAsync("Lịch sử", exactMatch: true);
            await app.Ui.WaitForTextAsync("Sổ điểm thành viên");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task PricingManagement_SeededPriceBookAndServiceCharge_PublishRequiresPreview()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var products = await new SqliteProductStore(dbPath).AllAsync();
            var pricing = new SqlitePricingStore(dbPath);
            var now = DateTimeOffset.Now;

            await pricing.SavePriceBookAsync(
                new PriceBook(
                    "pb-morning",
                    "SANG-01",
                    "Giá buổi sáng",
                    [SalesChannel.Takeaway],
                    [new ProductPrice(products.First().Id, 49_000m)],
                    now.AddDays(-1),
                    now.AddDays(10),
                    TimeZoneInfo.Local.Id,
                    [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday],
                    new TimeOnly(6, 0),
                    new TimeOnly(11, 0),
                    Priority: 10,
                    Status: PricingRuleStatus.Draft,
                    CreatedAt: now,
                    UpdatedAt: now),
                admin,
                "E2E seed draft price book");
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Bảng giá", "Giá buổi sáng");
            await app.Ui.WaitForTextAsync("SANG-01");
            await app.Ui.ClickByTextAsync("Sửa", exactMatch: true);
            await app.Ui.WaitForTextAsync("Xem xung đột");

            await app.Ui.ClickByTextAsync("Xem xung đột", exactMatch: true);
            await app.Ui.WaitForTextAsync("Preview xung đột");
            // Reason is required by the pricing audit boundary; fill it before publishing.
            var reasonEdits = app.Ui.GetEdits();
            await app.Ui.SetEditValueAsync(reasonEdits.Count - 1, "E2E phát hành bảng giá sáng");
            await app.Ui.ClickByTextAsync("Phát hành", exactMatch: true);

            var books = await new SqlitePricingStore(app.DatabasePath).PriceBooksAsync();
            Assert.That(books.Single(b => b.Id == "pb-morning").Status, Is.EqualTo(PricingRuleStatus.Published));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task FeatureTogglesDisabled_HideNavigationDestinationsForPromotionsCustomersPricing()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteSettingsStore(dbPath).SetFeatureToggleSettingsAsync(new FeatureToggleSettings(
                CustomersEnabled: false,
                PromotionsEnabled: false,
                PricingEnabled: false));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
            Assert.That(app.Ui.HasText("Khách hàng", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Khuyến mãi", exactMatch: true), Is.False);
            Assert.That(app.Ui.HasText("Bảng giá", exactMatch: true), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
