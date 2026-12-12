using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase3C2MvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase3C2MvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-phase3c2-tests-" + Guid.NewGuid().ToString("N"));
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
    public async Task DataProtectionModel_SavesScheduleCreatesBackupValidates_AndQueuesRestore()
    {
        await BootstrapAuthenticatedShiftAsync();
        var backupDir = Path.Combine(_tempDir, "backups");

        var model = _services.GetRequiredService<DataProtectionModel>();
        await model.InitializeAsync();
        Assert.True(await model.FeatureEnabled.Value());

        await model.DestinationInput.UpdateAsync(_ => backupDir);
        await model.ScheduleEnabled.SetAsync(true);
        await model.IntervalHoursInput.UpdateAsync(_ => "12");
        await model.SaveScheduleAsync();
        Assert.False(await model.FeedbackIsError.Value());

        await model.CreateBackupAsync();
        Assert.False(await model.FeedbackIsError.Value());
        var backups = Directory.GetFiles(backupDir, "*.bbbackup");
        Assert.Single(backups);

        await model.ExportBusinessDataAsync();
        Assert.False(await model.FeedbackIsError.Value());
        // The business-data export is a zip of CSV files plus a README, written next to the backups.
        var exports = Directory.GetFiles(backupDir, "*.zip");
        Assert.Single(exports);
        using (var archive = System.IO.Compression.ZipFile.OpenRead(exports[0]))
        {
            var names = archive.Entries.Select(entry => entry.FullName).ToList();
            Assert.Contains("orders.csv", names);
            Assert.Contains("README.txt", names);
        }

        await model.RestoreFilePathInput.UpdateAsync(_ => backups[0]);
        await model.ValidateRestoreFileAsync();
        Assert.True(await model.HasRestoreValidation.Value());
        Assert.True(await model.RestoreIsValid.Value());

        if (await model.RequiresDeviceIdentityConfirmation.Value())
            await model.DeviceIdentityConfirmed.SetAsync(true);

        // Wrong confirmation must be rejected
        await model.RestoreConfirmationInput.UpdateAsync(_ => "WRONG");
        await model.QueueRestoreAsync();
        Assert.True(await model.FeedbackIsError.Value());
        Assert.False(await model.RestorePending.Value());

        await model.RestoreConfirmationInput.UpdateAsync(_ => "KHÔI PHỤC");
        await model.QueueRestoreAsync();
        Assert.False(await model.FeedbackIsError.Value());
        Assert.True(await model.RestorePending.Value());
    }

    [Fact]
    public async Task DataOnboardingModel_LoadsPreviewCommitsRollsBackCsv_AndNavigatesWizard()
    {
        await BootstrapAuthenticatedShiftAsync();

        var model = _services.GetRequiredService<DataOnboardingModel>();
        await model.InitializeAsync();
        Assert.True(await model.FeatureEnabled.Value());
        Assert.False(string.IsNullOrWhiteSpace(await model.WizardStepTitleText.Value()));

        await model.MoveStepNextAsync();
        Assert.True(await model.CanWizardPrev.Value());

        var (templateName, templateCsv) = await model.BuildTemplateExportAsync();
        Assert.EndsWith(".csv", templateName);
        Assert.False(string.IsNullOrWhiteSpace(templateCsv));

        var csvPath = Path.Combine(_tempDir, "categories.csv");
        await File.WriteAllTextAsync(csvPath, templateCsv);
        await model.CsvFilePathInput.UpdateAsync(_ => csvPath);
        await model.LoadCsvFromPathAsync();
        Assert.False(await model.FeedbackIsError.Value());
        Assert.Equal("categories.csv", await model.CsvFileNameText.Value());

        await model.PreviewAsync();
        Assert.True(await model.HasPreview.Value());
        Assert.True(await model.CanCommit.Value());

        await model.CommitAsync();
        Assert.False(await model.FeedbackIsError.Value());
        Assert.False(await model.HasPreview.Value());

        var batches = await model.Batches.Value();
        Assert.NotNull(batches);
        Assert.NotEmpty(batches!);
        var latest = batches![0];
        Assert.True(latest.CanRollback);

        await model.RollbackBatchAsync(latest);
        Assert.False(await model.FeedbackIsError.Value());
        var updatedBatches = await model.Batches.Value();
        Assert.Equal("Đã rollback", updatedBatches![0].StatusLabel);

        var checks = await model.Checks.Value();
        Assert.NotNull(checks);
        Assert.NotEmpty(checks!);
    }

    [Fact]
    public async Task HardwareSupportModel_ValidatesPortRunsProbe_AndExportsBundle()
    {
        await BootstrapAuthenticatedShiftAsync();

        var model = _services.GetRequiredService<HardwareSupportModel>();
        await model.InitializeAsync();
        Assert.True(await model.FeatureEnabled.Value());

        await model.PortInput.UpdateAsync(_ => "not-a-port");
        await model.TestNetworkEndpointAsync();
        Assert.True(await model.FeedbackIsError.Value());

        await model.TestReceiptPrinterAsync();
        var results = await model.Results.Value();
        Assert.NotNull(results);
        Assert.NotEmpty(results!);

        var bundle = await model.ExportDiagnosticsBundleAsync();
        Assert.EndsWith(".zip", bundle.FileName);
        Assert.NotEmpty(bundle.Content);
    }

    [Fact]
    public async Task SupportDiagnosticsModel_LoadsIdentityValidatesBadLicense_AndExportsBundle()
    {
        await BootstrapAuthenticatedShiftAsync();

        var model = _services.GetRequiredService<SupportDiagnosticsModel>();
        await model.InitializeAsync();
        Assert.True(await model.FeatureEnabled.Value());
        Assert.False(string.IsNullOrWhiteSpace(await model.AppBuildText.Value()));

        await model.LicenseFilePathInput.UpdateAsync(_ => Path.Combine(_tempDir, "missing-license.json"));
        await model.ImportLicenseFromPathAsync();
        Assert.False(string.IsNullOrWhiteSpace(await model.LicenseFileError.Value()));

        var badJsonPath = Path.Combine(_tempDir, "bad-license.json");
        await File.WriteAllTextAsync(badJsonPath, "not-valid-json");
        await model.LicenseFilePathInput.UpdateAsync(_ => badJsonPath);
        await model.ImportLicenseFromPathAsync();
        Assert.False(string.IsNullOrWhiteSpace(await model.LicenseFileError.Value()));

        await model.TestReceiptPrinterAsync();
        Assert.False(string.IsNullOrWhiteSpace(await model.ReceiptResultText.Value()));

        await model.ExportSupportBundleAsync();
        Assert.False(await model.FeedbackIsError.Value());
        Assert.StartsWith("Đã tạo ", await model.BundleFileNameText.Value());
        Assert.False(string.IsNullOrWhiteSpace(await model.BundleDetailsText.Value()));
    }
}
