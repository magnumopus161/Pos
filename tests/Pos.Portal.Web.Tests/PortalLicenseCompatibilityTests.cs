using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// The website owns a copy of the licence payload because it must not reference the POS domain projects.
/// These tests are the guard: a licence issued here is handed to the real desktop verifier
/// (<see cref="SignedEnvelopeVerifier"/>) and the real policy (<see cref="LicensePolicy"/>), so the two
/// definitions can never drift apart in property names, serialization or signature algorithm.
/// </summary>
public sealed class PortalLicenseCompatibilityTests
{
    [Fact]
    public async Task Verified_account_signed_webhook_persists_period_and_replays_do_not_extend()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var (account, token) = await host.Accounts.RegisterAsync("Buyer@Example.com", "correct horse battery staple");
        Assert.Null(await host.Accounts.AuthenticateAsync(account.Email, "correct horse battery staple"));
        Assert.False(await host.Accounts.VerifyAsync(account.Id, "incorrect"));
        Assert.True(await host.Accounts.VerifyAsync(account.Id, token));
        Assert.False(await host.Accounts.VerifyAsync(account.Id, token));
        Assert.NotEqual("correct horse battery staple", account.PasswordHash);
        Assert.NotEqual(token, account.VerificationHash);
        await Assert.ThrowsAsync<SQLite.SQLiteException>(() =>
            host.Accounts.RegisterAsync("buyer@example.com", "another long secure password"));
        Assert.NotNull(await new PortalAccountStore(host.Options).AuthenticateAsync(
            "buyer@example.com", "correct horse battery staple"));
        Assert.Null(await host.Accounts.AuthenticateAsync(account.Email, "wrong password value"));
        Assert.NotNull(await host.Accounts.AuthenticateAsync("BUYER@EXAMPLE.COM", "correct horse battery staple"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Checkout.PrepareSubscriptionAsync(
            host.Accounts, "other-account", "lite", "monthly", "Cafe"));
        var prepared = await host.Checkout.PrepareSubscriptionAsync(host.Accounts, account.Id,
            "lite", "monthly", "Cafe");
        var order = prepared.Order!;
        Assert.NotNull(order);
        Assert.True(order.PaymentPending);
        Assert.Equal(PortalSubscriptionPricing.Rates[order.PlanCode].Monthly, order.AmountVnd);
        Assert.Equal(account.Id, (await host.Store.FindByReferenceAsync(order.Reference))!.AccountId);
        Assert.Null((await host.Checkout.GetSubscriptionLicenseAsync(account.Id, order.Reference)).Content);
        // Until the first payment settles, no second link/order for the same subscription.
        // A failed provider-link request therefore requires reconciliation, not a second charge.
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Store.CreateAsync(
            PortalPlanCatalog.Lite, account.Email, "", account.Email, "Cafe", PortalOptions.PayOsProvider,
            null, account.Id, order.SubscriptionId, "monthly", order.AmountVnd));
        // The test gateway intentionally has no reachable provider; the signed webhook below
        // exercises settlement without claiming a real bank/payment link was created.
        var body = host.PayOsWebhookBody(order);
        var paid = await host.Checkout.HandleNotificationAsync(body);
        Assert.Equal(PortalPaymentOutcome.LicenseIssued, paid.Outcome);
        var license = (await host.Store.FindByReferenceAsync(order.Reference))!.LicenseJson;
        Assert.NotNull(license);
        var (ownedFile, ownedError) = await host.Checkout.GetSubscriptionLicenseAsync(account.Id, order.Reference);
        Assert.Null(ownedError);
        Assert.Equal(license, ownedFile);
        Assert.Null((await host.Checkout.GetSubscriptionLicenseAsync("other-account", order.Reference)).Content);
        Assert.Null((await host.Checkout.GetSubscriptionLicenseAsync(account.Id, "POS-OTHER")).Content);
        Assert.Equal(license, (await new PortalCheckoutService(host.Options, new PortalOrderStore(host.Options),
            new PortalAccountStore(host.Options), host.Signer, [host.Manual, host.PayOs])
            .GetSubscriptionLicenseAsync(account.Id, order.Reference)).Content);
        var (blockedDownload, downloadError) = await host.Checkout.GetLicenseAsync(order.Reference, order.DownloadToken);
        Assert.Null(blockedDownload);
        Assert.Contains("chưa mở", downloadError);
        Assert.False(SignedEnvelopeVerifier.Verify<LicenseEntitlement>(
            System.Text.Json.JsonSerializer.Deserialize<SignedEnvelope>(license!)!, host.PublicKeyPem).Perpetual);
        Assert.Equal(PortalPaymentOutcome.AlreadyPaid, (await host.Checkout.HandleNotificationAsync(body)).Outcome);
        Assert.Equal(license, (await host.Store.FindByReferenceAsync(order.Reference))!.LicenseJson);
    }

    [Fact]
    public async Task Fast_paid_callback_during_link_creation_does_not_revert_subscription_to_pending()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var (account, token) = await host.Accounts.RegisterAsync("fast@example.com", "long secure test password");
        Assert.True(await host.Accounts.VerifyAsync(account.Id, token));
        var gateway = new PaidBeforeLinkGateway(async order =>
            await host.Store.CommitPaidPeriodAsync(order.ProviderOrderCode, order.AmountVnd,
                "link-fast", "bank-fast", host.Signer));
        var checkout = new PortalCheckoutService(host.Options, host.Store, host.Accounts,
            host.Signer, [host.Manual, gateway]);
        var result = await checkout.PrepareSubscriptionAsync(host.Accounts, account.Id, "lite", "monthly", "Cafe");
        Assert.Null(result.Warning);
        Assert.True(result.Order!.IsPaid);
        var stored = (await host.Store.FindByReferenceAsync(result.Order.Reference))!;
        Assert.True(stored.IsPaid);
        Assert.NotNull(stored.LicenseJson);
        Assert.Equal("https://pay.example/link", stored.ProviderCheckoutUrl);
        Assert.Equal(stored.LicenseJson, result.Order.LicenseJson);
    }

    sealed class PaidBeforeLinkGateway(Func<PortalOrder, Task> onCreate) : IPortalPaymentGateway
    {
        public string Name => PortalOptions.PayOsProvider;
        public async Task<PortalPaymentIntent> CreateAsync(PortalOrder order, CancellationToken cancellationToken = default)
        {
            await onCreate(order);
            return new PortalPaymentIntent(Name, "https://pay.example/link", null);
        }
        public PortalPaymentNotification ParseNotification(string body) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Subscription_ledger_commits_payment_and_signed_period_atomically_once()
    {
        using var host = new PortalTestHost();
        var plan = PortalPlanCatalog.Lite;
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Store.CreateAsync(plan,
            "Buyer", "", "a@example.com", "Cafe", "manual", null,
            "account-one", "subscription-one", "monthly", PortalSubscriptionPricing.Rates[plan.Code].Monthly));
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Store.CreateAsync(plan,
            "Buyer", "", "a@example.com", "Cafe", "payos", null,
            "account-one", "", "monthly", PortalSubscriptionPricing.Rates[plan.Code].Monthly));
        var first = await host.Store.CreateAsync(plan, "Buyer", "0905123456", "a@example.com", "Cafe", "payos", null);
        first.AccountId = "acct-one";
        first.SubscriptionId = "sub-one";
        first.BillingPeriod = "monthly";
        first.AmountVnd = PortalSubscriptionPricing.Rates[plan.Code].Monthly;
        await host.Store.UpdateAsync(first);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Store.CommitPaidPeriodAsync(
            first.ProviderOrderCode, first.AmountVnd + 1, null, null, host.Signer));
        Assert.True((await host.Store.FindByReferenceAsync(first.Reference))!.PaymentPending);
        var period = await host.Store.CommitPaidPeriodAsync(first.ProviderOrderCode, first.AmountVnd,
            "link-1", "bank-1", host.Signer);
        Assert.Equal(period.LicenseJson, (await host.Store.FindByReferenceAsync(first.Reference))!.LicenseJson);
        // Provider link response may arrive after the paid webhook. URL-only write must
        // preserve the already committed paid status and signed entitlement.
        await host.Store.SetCheckoutUrlAsync(first.ProviderOrderCode, "https://pay.example/link");
        var afterLateLink = (await host.Store.FindByReferenceAsync(first.Reference))!;
        Assert.True(afterLateLink.IsPaid);
        Assert.Equal(period.LicenseJson, afterLateLink.LicenseJson);
        Assert.Equal("https://pay.example/link", afterLateLink.ProviderCheckoutUrl);
        var replay = await host.Store.CommitPaidPeriodAsync(first.ProviderOrderCode, first.AmountVnd,
            "link-replay", "bank-replay", host.Signer);
        var concurrentReplays = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            host.Store.CommitPaidPeriodAsync(first.ProviderOrderCode, first.AmountVnd,
                "link-replay", "bank-replay", host.Signer)));
        Assert.All(concurrentReplays, same => Assert.Equal(period.Id, same.Id));
        Assert.Equal(period.Id, replay.Id);
        Assert.Equal(period.LicenseJson, replay.LicenseJson);
        var second = await host.Store.CreateAsync(plan, "Buyer", "0905123456", "a@example.com", "Cafe", "payos", null);
        second.AccountId = first.AccountId;
        second.SubscriptionId = first.SubscriptionId;
        second.BillingPeriod = "yearly";
        second.AmountVnd = PortalSubscriptionPricing.Rates[plan.Code].Yearly;
        await host.Store.UpdateAsync(second);
        var next = await host.Store.CommitPaidPeriodAsync(second.ProviderOrderCode, second.AmountVnd,
            "link-2", "bank-2", host.Signer);
        Assert.Equal(DateTimeOffset.Parse(period.ExpiresAt).AddYears(1), DateTimeOffset.Parse(next.ExpiresAt));
        Assert.NotEqual(period.OrderReference, next.OrderReference);
        var other = await host.Store.CreateAsync(plan, "Buyer", "0905123456", "a@example.com", "Cafe", "payos", null);
        other.AccountId = "other-account";
        other.SubscriptionId = first.SubscriptionId;
        other.BillingPeriod = "monthly";
        other.AmountVnd = first.AmountVnd;
        await host.Store.UpdateAsync(other);
        await Assert.ThrowsAsync<InvalidOperationException>(() => host.Store.CommitPaidPeriodAsync(
            other.ProviderOrderCode, other.AmountVnd, "link-3", "bank-3", host.Signer));
        Assert.True((await host.Store.FindByReferenceAsync(other.Reference))!.PaymentPending);
    }

    [Fact]
    public async Task Existing_orders_table_adds_optional_subscription_columns_without_removing_old_data()
    {
        using var host = new PortalTestHost();
        var dbPath = host.Options.OrdersDatabasePath;
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        using (var connection = new SQLite.SQLiteConnection(dbPath))
        {
            connection.Execute("CREATE TABLE orders (Id INTEGER PRIMARY KEY AUTOINCREMENT, Reference TEXT, PlanCode TEXT)");
            connection.Execute("INSERT INTO orders (Reference, PlanCode) VALUES (?, ?)", "POS-LEGACY", "lite");
        }
        var legacy = await host.Store.FindByReferenceAsync("POS-LEGACY");
        Assert.NotNull(legacy);
        Assert.Equal("lite", legacy!.PlanCode);
        Assert.Empty(legacy.AccountId);
        Assert.Empty(legacy.SubscriptionId);
        Assert.Empty(legacy.BillingPeriod);
    }

    [Fact]
    public async Task Paid_subscription_period_is_signed_expires_and_rejects_wrong_amount_or_replay()
    {
        using var host = new PortalTestHost();
        var plan = PortalPlanCatalog.Lite;
        var order = await host.Store.CreateAsync(plan, "Buyer", "0905123456", "a@example.com", "Cafe", host.Manual.Name, null);
        order.AccountId = "account-one";
        order.SubscriptionId = "subscription-one";
        order.BillingPeriod = "monthly";
        order.AmountVnd = PortalSubscriptionPricing.Rates[plan.Code].Monthly;
        await host.Store.UpdateAsync(order);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            host.Checkout.ConfirmPaymentAsync(order.Reference, "legacy confirmation"));
        Assert.True((await host.Store.FindByReferenceAsync(order.Reference))!.PaymentPending);
        Assert.Throws<InvalidOperationException>(() => host.Signer.BuildPaidSubscriptionPeriod(order));
        using (var payOsHost = new PortalTestHost(PortalOptions.PayOsProvider))
        {
            var tagged = await payOsHost.Store.CreateAsync(plan, "Buyer", "0905123456", "a@example.com", "Cafe", payOsHost.PayOs.Name, null);
            tagged.AccountId = "account-one";
            tagged.SubscriptionId = "subscription-one";
            tagged.BillingPeriod = "monthly";
            tagged.AmountVnd = PortalSubscriptionPricing.Rates[plan.Code].Monthly;
            await payOsHost.Store.UpdateAsync(tagged);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                payOsHost.Checkout.HandleNotificationAsync(payOsHost.PayOsWebhookBody(tagged, tagged.AmountVnd)));
            Assert.True((await payOsHost.Store.FindByReferenceAsync(tagged.Reference))!.PaymentPending);
        }
        Assert.False(await host.Store.TryMarkPaidAsync(order.ProviderOrderCode, null, "legacy bypass"));
        Assert.True((await host.Store.FindByReferenceAsync(order.Reference))!.PaymentPending);
        // Construct a verified paid receipt for the pure signer contract; manual bank
        // confirmation is deliberately not allowed to mutate a tagged persisted order.
        order.State = PortalOrderState.Paid;
        order.PaidAt = DateTimeOffset.UtcNow.ToString("O");
        var first = host.Signer.BuildPaidSubscriptionPeriod(order);
        var signed = host.Signer.Sign(first);
        var desktop = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(
            new SignedEnvelope(signed.Payload, signed.Signature), host.PublicKeyPem);
        Assert.False(desktop.Perpetual);
        Assert.Equal(7, desktop.OfflineGraceDays);
        Assert.Equal(first.ExpiresAt, desktop.ExpiresAt);
        Assert.Equal(first.IssuedAt.AddMonths(1), desktop.ExpiresAt);
        Assert.Equal(LicenseState.Active, LicensePolicy.Evaluate(desktop, first.IssuedAt, null,
            first.IssuedAt, first.ExpiresAt.AddDays(-1)).State);
        Assert.Equal(LicenseState.OfflineGrace, LicensePolicy.Evaluate(desktop, first.IssuedAt, null,
            first.IssuedAt, first.ExpiresAt.AddDays(1)).State);
        Assert.Equal(LicenseState.Expired, LicensePolicy.Evaluate(desktop, first.IssuedAt, null,
            first.IssuedAt, first.ExpiresAt.AddDays(8)).State);
        Assert.Equal(SubscriptionPlans.Lite.Modules, desktop.Modules);
        Assert.Equal(order.Reference, desktop.LastPaidOrderReference);
        Assert.Throws<InvalidOperationException>(() => host.Signer.BuildPaidSubscriptionPeriod(order, signed));
        Assert.Throws<InvalidDataException>(() => host.Signer.BuildPaidSubscriptionPeriod(order,
            signed with { Signature = Convert.ToBase64String(new byte[64]) }));
        // The gateway matches the stored order amount, not today's price list: changing
        // pricing after checkout must not strand a bank-confirmed order.
        var quotedAmount = order.AmountVnd;
        order.AmountVnd = 0;
        Assert.Throws<InvalidOperationException>(() => host.Signer.BuildPaidSubscriptionPeriod(order));
        order.AmountVnd = quotedAmount;
        Assert.Throws<InvalidOperationException>(() => host.Signer.BuildPaidSubscriptionPeriod(order,
            host.Signer.Sign(first with { CustomerId = "cus-other" })));
        Assert.Throws<InvalidOperationException>(() => host.Signer.IssueLicenseFile(order, order.PaidAtUtc!.Value));

        var renewal = new PortalOrder
        {
            Reference = "POS-RENEWAL", PlanCode = plan.Code, AccountId = order.AccountId,
            SubscriptionId = order.SubscriptionId, BillingPeriod = "yearly",
            AmountVnd = PortalSubscriptionPricing.Rates[plan.Code].Yearly,
            OrganizationName = order.OrganizationName, State = PortalOrderState.Paid,
            CreatedAt = first.IssuedAt.AddTicks(1).ToString("O"),
            PaidAt = first.IssuedAt.AddTicks(1).ToString("O"),
        };
        var renewed = host.Signer.BuildPaidSubscriptionPeriod(renewal, signed);
        Assert.Equal(first.LicenseId, renewed.LicenseId);
        Assert.Equal(renewal.PaidAtUtc, renewed.IssuedAt); // renewal paid before expiry
        Assert.Equal(first.ExpiresAt.AddYears(1), renewed.ExpiresAt);
        Assert.Equal(renewal.Reference, renewed.LastPaidOrderReference);
    }

    [Fact]
    public async Task Configured_subscription_quote_survives_price_change_before_provider_confirmation()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var (account, token) = await host.Accounts.RegisterAsync("price@example.com", "long secure test password");
        Assert.True(await host.Accounts.VerifyAsync(account.Id, token));
        var values = PortalSubscriptionPricing.Rates.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.OrdinalIgnoreCase);
        values["lite"] = (75_000, 750_000);
        var configured = new Microsoft.Extensions.Configuration.ConfigurationManager();
        foreach (var (code, price) in values)
        {
            configured[$"Portal:SubscriptionPrices:{code}:Monthly"] = price.Monthly.ToString();
            configured[$"Portal:SubscriptionPrices:{code}:Yearly"] = price.Yearly.ToString();
        }
        var quotedCheckout = new PortalCheckoutService(host.Options, host.Store, host.Accounts,
            host.Signer, [host.Manual, host.PayOs], new PortalSubscriptionPriceSchedule(configured));
        var created = await quotedCheckout.PrepareSubscriptionAsync(host.Accounts, account.Id,
            "lite", "monthly", "Cafe");
        Assert.Equal(75_000, created.Order!.AmountVnd);
        // Restart with a new rate schedule: settlement must compare the provider to the stored quote.
        var settled = await host.Checkout.HandleNotificationAsync(host.PayOsWebhookBody(created.Order));
        Assert.Equal(PortalPaymentOutcome.LicenseIssued, settled.Outcome);
        Assert.NotNull((await host.Store.FindByReferenceAsync(created.Order.Reference))!.LicenseJson);
    }

    [Fact]
    public void Subscription_prices_are_configured_as_one_validated_server_owned_schedule()
    {
        var original = PortalSubscriptionPricing.Rates;
        var values = new Dictionary<string, string?>();
        foreach (var (code, rate) in original)
        {
            values[$"Portal:SubscriptionPrices:{code}:Monthly"] = rate.Monthly.ToString();
            values[$"Portal:SubscriptionPrices:{code}:Yearly"] = rate.Yearly.ToString();
        }
        var config = new Microsoft.Extensions.Configuration.ConfigurationManager();
        Assert.Throws<InvalidOperationException>(() => new PortalSubscriptionPriceSchedule(config));
        foreach (var (key, value) in values) config[key] = value;
        Assert.Equal(original["lite"], new PortalSubscriptionPriceSchedule(config).ForPlan("lite"));
        config["Portal:SubscriptionPrices:lite:Monthly"] = "75000";
        Assert.Equal(75_000, new PortalSubscriptionPriceSchedule(config).ForPlan("lite").Monthly);
        config["Portal:SubscriptionPrices:lite:Monthly"] = "bad";
        Assert.Throws<InvalidOperationException>(() => new PortalSubscriptionPriceSchedule(config));
        config["Portal:SubscriptionPrices:lite:Monthly"] = "75000";
        config["Portal:SubscriptionPrices:pro-fnb:Yearly"] = null;
        Assert.Throws<InvalidOperationException>(() => new PortalSubscriptionPriceSchedule(config));
    }

    [Fact]
    public void Implementation_packages_are_service_quotes_not_licence_prices()
    {
        var defaults = new PortalImplementationPriceSchedule().Packages;
        Assert.Equal(new[] { 990_000, 1_490_000, 1_990_000, 2_990_000 },
            defaults.Select(package => package.PriceVnd));
        Assert.All(defaults, package => Assert.DoesNotContain("perpetual", package.Summary, StringComparison.OrdinalIgnoreCase));

        var config = new Microsoft.Extensions.Configuration.ConfigurationManager();
        config["Portal:ImplementationPackages:starter:Price"] = "1100000";
        Assert.Throws<InvalidOperationException>(() => new PortalImplementationPriceSchedule(config));
        foreach (var package in defaults)
            config[$"Portal:ImplementationPackages:{package.Code}:Price"] = package.PriceVnd.ToString();
        config["Portal:ImplementationPackages:starter:Price"] = "1100000";
        Assert.Equal(1_100_000,
            new PortalImplementationPriceSchedule(config).Packages.Single(package => package.Code == "starter").PriceVnd);
        config["Portal:ImplementationPackages:starter:Price"] = "-1";
        Assert.Throws<InvalidOperationException>(() => new PortalImplementationPriceSchedule(config));
    }

    [Fact]
    public void Subscription_feature_card_rows_cover_every_entitled_module_without_duplicate_labels()
    {
        var features = SubscriptionFeatureLabels.All;
        var codes = features.Select(feature => feature.Code).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.Equal(features.Count, features.Select(feature => feature.Label).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(3, features.Count(feature => feature.Code == "sales"));
        Assert.Equal(SubscriptionPlanModules.ForCode("pro-fnb").OrderBy(code => code), codes.OrderBy(code => code));
        foreach (var plan in PortalPlanCatalog.All)
            Assert.All(SubscriptionPlanModules.ForCode(plan.Code), module => Assert.Contains(module, codes));
    }

    [Fact]
    public void Future_subscription_prices_match_core_without_replacing_perpetual_prices()
    {
        Assert.Equal(SubscriptionPricing.All.Count, PortalSubscriptionPricing.Rates.Count);
        foreach (var tier in SubscriptionPlans.All)
            Assert.Equal(tier.Modules, SubscriptionPlanModules.ForCode(tier.Code));
        foreach (var rate in SubscriptionPricing.All)
        {
            var portal = PortalSubscriptionPricing.Rates[rate.PlanCode];
            Assert.Equal(rate.MonthlyVnd, portal.Monthly);
            Assert.Equal(rate.YearlyVnd, portal.Yearly);
            Assert.NotEqual(LicensePlans.ByCode(rate.PlanCode).OneTimePriceVnd, portal.Monthly);
        }
    }

    [Fact]
    public void Public_plan_descriptions_match_the_desktop_catalogue()
    {
        foreach (var plan in LicensePlans.All)
            Assert.Equal(plan.Description, PortalCopy.PlanDescription(plan.Code));
    }

    [Fact]
    public async Task Licence_issued_for_a_paid_order_is_accepted_by_the_desktop_verifier()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("pro-fnb");
        var plan = PortalPlanCatalog.Find("pro-fnb")!;

        var file = host.Signer.IssueLicenseFile(order, order.PaidAtUtc!.Value);

        // Exactly how SupportDiagnostics.razor reads the file the buyer imports.
        var envelope = JsonSerializer.Deserialize<SignedEnvelope>(file);
        Assert.NotNull(envelope);
        Assert.Equal("ECDSA-P256-SHA256", envelope!.Algorithm);

        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(envelope, host.PublicKeyPem);
        Assert.Equal($"lic-{order.Reference}", entitlement.LicenseId);
        Assert.Equal(plan.Code, entitlement.Edition);
        Assert.Equal(plan.IncludedModules, entitlement.Modules);
        Assert.Equal(plan.IncludedStores, entitlement.StoreLimit);
        Assert.Equal(plan.IncludedDevices, entitlement.DeviceLimit);
        Assert.Equal(order.OrganizationName, entitlement.OrganizationName);
        Assert.True(entitlement.Perpetual);
        Assert.Equal(order.PaidAtUtc!.Value.AddYears(1), entitlement.SupportUntil);
        Assert.True(entitlement.ExpiresAt > entitlement.IssuedAt);
        Assert.True(entitlement.OfflineGraceDays >= 0);
    }

    [Theory]
    [InlineData("mini", false, false, false)]
    [InlineData("lite", true, false, false)]
    [InlineData("standard", true, true, false)]
    [InlineData("pro-fnb", true, true, true)]
    public async Task Browser_purchase_payment_and_signed_licence_keep_plan_modules(
        string planCode, bool tables, bool kitchen, bool inventory)
    {
        using var host = new PortalTestHost();
        var purchase = await host.SeedLegacyOrderAsync(host.ValidRequest(planCode));
        Assert.True(purchase.Succeeded);
        Assert.NotNull(purchase.Order);
        Assert.Equal(PortalPlanCatalog.Find(planCode)!.OneTimePriceVnd, purchase.Order!.AmountVnd);
        var (unpaid, _) = await host.Checkout.GetLicenseAsync(purchase.Order.Reference, purchase.Order.DownloadToken);
        Assert.Null(unpaid);
        var confirmed = await host.Checkout.ConfirmPaymentAsync(purchase.Order.Reference, "test transfer");
        Assert.True(confirmed!.IsPaid);
        var (download, error) = await host.Checkout.GetLicenseAsync(purchase.Order.Reference, purchase.Order.DownloadToken);
        Assert.Null(error);
        Assert.NotNull(download);
        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(
            JsonSerializer.Deserialize<SignedEnvelope>(download!.Content)!, host.PublicKeyPem);
        Assert.Equal(planCode, entitlement.Edition);
        Assert.Equal(PortalPlanCatalog.Find(planCode)!.IncludedModules, entitlement.Modules);
        Assert.Contains(LicenseModules.Sales, entitlement.Modules);
        Assert.Equal(tables, entitlement.Modules.Contains(LicenseModules.Tables));
        Assert.Equal(kitchen, entitlement.Modules.Contains(LicenseModules.Kitchen));
        Assert.Equal(inventory, entitlement.Modules.Contains(LicenseModules.Inventory));
        Assert.Equal(download.Content, (await host.Checkout.GetLicenseAsync(purchase.Order.Reference, purchase.Order.DownloadToken)).License!.Content);
    }

    [Fact]
    public async Task Issued_licence_evaluates_as_active_and_keeps_selling()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("lite");
        var file = host.Signer.IssueLicenseFile(order, DateTimeOffset.UtcNow);

        var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(
            JsonSerializer.Deserialize<SignedEnvelope>(file)!, host.PublicKeyPem);

        // Two years later: the one-time purchase must still start a sale, with support/update expired.
        var now = DateTimeOffset.UtcNow.AddYears(2);
        var status = LicensePolicy.Evaluate(entitlement, DateTimeOffset.UtcNow, null, now, now);

        Assert.Equal(LicenseState.Active, status.State);
        Assert.True(status.CanStartSale);
        Assert.True(status.Perpetual);
        Assert.Contains("vẫn sử dụng được", status.Message);
    }

    [Fact]
    public void Entitlement_payload_names_match_the_desktop_record()
    {
        var desktop = typeof(LicenseEntitlement).GetProperties().Select(property => property.Name).OrderBy(name => name);
        var portal = typeof(PortalLicenseEntitlement).GetProperties().Select(property => property.Name).OrderBy(name => name);

        // A renamed or added field would silently produce licences the app cannot read.
        Assert.Equal(desktop, portal);
    }

    [Fact]
    public async Task Tampered_payload_and_foreign_key_are_both_rejected()
    {
        using var host = new PortalTestHost();
        var order = await host.CreatePaidOrderAsync("mini");
        var envelope = host.Signer.Sign(host.Signer.BuildEntitlement(order, PortalPlanCatalog.Find("mini")!, DateTimeOffset.UtcNow));

        var payload = Convert.FromBase64String(envelope.Payload);
        payload[^2] ^= 0x01;
        var tampered = envelope with { Payload = Convert.ToBase64String(payload) };
        Assert.Throws<InvalidDataException>(() =>
            SignedEnvelopeVerifier.Verify<LicenseEntitlement>(ToEnvelope(tampered), host.PublicKeyPem));

        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Throws<InvalidDataException>(() =>
            SignedEnvelopeVerifier.Verify<LicenseEntitlement>(ToEnvelope(envelope), otherKey.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void Signer_refuses_a_non_p256_key_and_a_mismatched_public_key()
    {
        using var rsaHost = new PortalTestHost();
        var mismatched = rsaHost.Options with { LicensePublicKeyPem = "" };
        using var otherKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var wrongPair = rsaHost.Options with { LicensePublicKeyPem = otherKey.ExportSubjectPublicKeyInfoPem() };

        Assert.False(new PortalLicenseSigner(wrongPair).VerifyKeyPair());

        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var notP256 = mismatched with { LicensePrivateKeyPem = p384.ExportECPrivateKeyPem(), LicensePublicKeyPem = "" };
        var signer = new PortalLicenseSigner(notP256);
        var exception = Assert.Throws<InvalidOperationException>(() => signer.Sign(
            new PortalLicenseEntitlement("lic-x", "mini", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1))));
        Assert.Contains("P-256", exception.Message);
    }

    static SignedEnvelope ToEnvelope(PortalSignedEnvelope envelope) =>
        JsonSerializer.Deserialize<SignedEnvelope>(JsonSerializer.Serialize(envelope))!;
}
