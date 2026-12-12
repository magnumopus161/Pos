using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase3C1MvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase3C1MvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-phase3c1-tests-" + Guid.NewGuid().ToString("N"));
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

    private async Task<string> PaySampleOrderAsync()
    {
        var categories = _services.GetRequiredService<SqliteCategoryStore>();
        var products = _services.GetRequiredService<SqliteProductStore>();
        var settings = _services.GetRequiredService<SqliteSettingsStore>();
        await settings.SetVatPolicyAsync(0m, VatPricingMode.TaxInclusive);
        await categories.SaveAsync(new Category("cat-sample", "Cà phê"));
        var product = new Product("prod-sample", "Cà phê sữa", 50_000m, "Cà phê", categoryId: "cat-sample");
        await products.SaveAsync(product);

        var cartBridge = _services.GetRequiredService<CartMvuxBridge>();
        cartBridge.AddProduct(product);

        using var checkout = _services.GetRequiredService<CheckoutModel>();
        await checkout.InitializeAsync();
        await checkout.SetTenderedAmountAsync(50_000m);
        await checkout.ConfirmAsync();
        var view = await checkout.View.Value();
        return view!.PaidOrderCode;
    }

    [Fact]
    public async Task FinancialCorrectionsModel_FindsOrderValidatesReason_AndAppliesFullRefund()
    {
        await BootstrapAuthenticatedShiftAsync();
        var orderCode = await PaySampleOrderAsync();

        var model = _services.GetRequiredService<FinancialCorrectionsModel>();
        await model.InitializeAsync();
        await model.OpenEditorAsync();
        await model.OrderCodeInput.UpdateAsync(_ => orderCode);
        await model.LoadOrderAsync();

        Assert.True(await model.HasLoadedOrder.Value());
        Assert.True(await model.CanSubmitEditor.Value());

        // Missing reason sets field error
        await model.ApplyAsync();
        Assert.Equal("Lý do hủy/hoàn tiền là bắt buộc.", await model.ReasonError.Value());
        Assert.True(await model.IsEditorOpen.Value());

        await model.ReasonInput.UpdateAsync(_ => "Khách đổi ý trước khi pha");
        await model.ApplyAsync();

        Assert.False(await model.IsEditorOpen.Value());
        Assert.Equal(1, await model.OperationCount.Value());
        var rows = await model.Rows.Value();
        Assert.Single(rows!);
        Assert.Equal(orderCode, rows![0].OrderCode);
    }

    [Fact]
    public async Task EInvoiceOperationsModel_ReconcilesPaidOrderInSandbox()
    {
        await BootstrapAuthenticatedShiftAsync();
        // The shipped default is "HĐĐT đang tắt"; the sandbox provider only issues once the mode is on.
        var invoiceSettings = _services.GetRequiredService<SqliteSettingsStore>();
        var current = await invoiceSettings.GetReceiptInvoiceSettingsAsync();
        await invoiceSettings.SetReceiptInvoiceSettingsAsync(
            current with { Invoice = current.Invoice with { Mode = EInvoiceMode.Optional } });
        var orderCode = await PaySampleOrderAsync();

        var model = _services.GetRequiredService<EInvoiceOperationsModel>();
        await model.InitializeAsync();

        Assert.True(await model.CorrectionSupported.Value());
        var items = await model.Items.Value();
        Assert.Contains(items!, i => i.OrderCode == orderCode);

        var target = items!.First(i => i.OrderCode == orderCode);
        if (target.CanReconcile)
            await model.ReconcileOrderAsync(target);

        items = await model.Items.Value();
        Assert.Contains(items!, i => i.OrderCode == orderCode && i.IsIssued);
    }

    [Fact]
    public async Task PaymentReconciliationModel_LoadsEmptySummaryCleanly()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<PaymentReconciliationModel>();
        await model.InitializeAsync();

        Assert.True(await model.FeatureEnabled.Value());
        Assert.False(await model.HasSummary.Value());
        await model.ClearFiltersAsync();
        Assert.Equal("all", await model.StatusFilterInput.Value());
    }

    [Fact]
    public async Task BranchReportsModel_ExportsAndReimportsPosReport()
    {
        await BootstrapAuthenticatedShiftAsync();
        await PaySampleOrderAsync();

        var settings = _services.GetRequiredService<ISettingsStore>();
        await settings.SetLocalStoreIdentityAsync(new LocalStoreIdentity(
            OrganizationId: "org-1",
            OrganizationName: "Beans & Bills",
            StoreId: "store-hn01",
            StoreCode: "HN01",
            StoreName: "Chi nhánh Cầu Giấy",
            DeviceId: "pos-1",
            DeviceName: "Quầy 1",
            LicenseId: "lic-1"));

        var exportDir = Path.Combine(_tempDir, "branch-out");
        var model = _services.GetRequiredService<BranchReportsModel>();
        await model.InitializeAsync();
        await model.DestinationInput.UpdateAsync(_ => exportDir);
        await model.ExportAsync();

        Assert.False(await model.FeedbackIsError.Value());
        var files = Directory.GetFiles(exportDir, "*" + BranchReportSerializer.FileExtension);
        Assert.Single(files);

        await model.ImportFilesAsync(files);
        Assert.True(await model.HasAggregate.Value());
        Assert.Equal(1, await model.StoreCount.Value());
        Assert.Equal(1, await model.OrderCount.Value());
        Assert.Equal(string.Empty, await model.RejectedWarning.Value());
    }

    [Fact]
    public async Task OnlineOrdersModel_MapsCatalogImportsOrder_AndProgressesToCompleted()
    {
        await BootstrapAuthenticatedShiftAsync();
        var categories = _services.GetRequiredService<ICategoryStore>();
        await categories.SaveAsync(new Category("cat-onl", "Trà"));
        var products = _services.GetRequiredService<IProductStore>();
        await products.SaveAsync(new Product("prod-onl", "Trà Vải", 40_000m, "Trà", categoryId: "cat-onl"));
        // Shop VAT off, so the channel's paid amount (40.000) matches the POS total and the order stays preparable.
        await _services.GetRequiredService<SqliteSettingsStore>().SetVatPolicyAsync(0m, VatPricingMode.TaxInclusive);

        var model = _services.GetRequiredService<OnlineOrdersModel>();
        await model.InitializeAsync();

        await model.BeginMappingAsync();
        await model.MappingChannelInput.UpdateAsync(_ => "GRABFOOD");
        await model.MappingExternalKeyInput.UpdateAsync(_ => "GF-TRA-VAI");
        await model.MappingInternalIdInput.UpdateAsync(_ => "prod-onl");
        await model.SaveMappingAsync();

        Assert.Single((await model.Mappings.Value())!);

        await model.BeginImportAsync();
        await model.ImportChannelInput.UpdateAsync(_ => "GRABFOOD");
        await model.ImportExternalOrderIdInput.UpdateAsync(_ => "GF-001");
        await model.ImportExternalProductInput.UpdateAsync(_ => "GF-TRA-VAI");
        await model.ImportQuantityInput.UpdateAsync(_ => "1");
        await model.ImportIsPaidInput.SetAsync(true);
        await model.ImportPaymentAmountInput.UpdateAsync(_ => "40000");
        await model.ImportProviderInput.UpdateAsync(_ => "GrabPay");
        await model.ImportReferenceInput.UpdateAsync(_ => "TXN-1");
        await model.ImportAsync();

        var orders = await model.Orders.Value();
        Assert.Single(orders!);
        Assert.True(orders![0].CanPrepare);

        await model.PrepareAsync(orders[0]);
        orders = await model.Orders.Value();
        Assert.True(orders![0].CanComplete);

        await model.CompleteAsync(orders[0]);
        orders = await model.Orders.Value();
        Assert.Equal("Hoàn tất", orders![0].StatusLabel);
    }

    [Fact]
    public async Task WorkforceModel_ClocksAttendanceSavesSchedule_AndExportsCsv()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<WorkforceModel>();
        await model.InitializeAsync();

        await model.ClockInAsync();
        Assert.True(await model.CanStartBreak.Value());
        Assert.True(await model.CanClockOut.Value());

        await model.StartBreakAsync();
        Assert.True(await model.CanEndBreak.Value());

        await model.EndBreakAsync();
        await model.ClockOutAsync();
        Assert.True(await model.CanClockIn.Value());

        await model.BeginScheduleAsync();
        await model.ScheduleReasonInput.UpdateAsync(_ => "Xếp ca sáng cho nhân viên");
        await model.SaveScheduleAsync();

        Assert.False(await model.IsScheduleEditorOpen.Value());
        Assert.Single((await model.Schedules.Value())!);

        var (fileName, csv) = await model.BuildCsvExportAsync();
        Assert.EndsWith(".csv", fileName, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Nhân viên,Giờ làm", csv);
    }
}
