using Pos.App;

namespace Pos.App.Tests;

public sealed class E2eStartupEvidenceTests
{
    [Fact]
    public void Explicit_e2e_data_profile_skips_legacy_migration_without_changing_normal_startup()
    {
        Assert.False(E2eStartupEvidence.ShouldMigrateLegacyData(["Pos.App.exe", "--e2e-data=C:\\synthetic-profile"]));
        Assert.False(E2eStartupEvidence.ShouldMigrateLegacyData(["Pos.App.exe", "--E2E-DATA=C:\\synthetic-profile"]));
        Assert.True(E2eStartupEvidence.ShouldMigrateLegacyData(["Pos.App.exe", "--e2e-bootstrap"]));
        Assert.True(E2eStartupEvidence.ShouldMigrateLegacyData(["Pos.App.exe", "--e2e-data-other=C:\\synthetic-profile"]));
    }

    [Fact]
    public void Redacted_nested_exception_evidence_contains_types_and_frames_never_messages_or_Data()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pos-startup-evidence-" + Guid.NewGuid().ToString("N"));
        var exception = CaptureSyntheticFailure();
        exception.Data["bearer"] = "synthetic-secret-data";
        Assert.True(E2eStartupEvidence.TryRecord(["--e2e-bootstrap", "--e2e-data=" + directory], exception));
        var evidence = File.ReadAllText(Path.Combine(directory, E2eStartupEvidence.FileName));
        Assert.Contains("System.InvalidOperationException HResult=0x", evidence);
        Assert.Contains("System.ArgumentException HResult=0x", evidence);
        Assert.Contains(nameof(CaptureSyntheticFailure), evidence);
        Assert.Contains("Runtime=", evidence);
        Assert.DoesNotContain("synthetic-secret-message", evidence);
        Assert.DoesNotContain("synthetic-secret-inner", evidence);
        Assert.DoesNotContain("synthetic-secret-data", evidence);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Normal_or_incomplete_launch_does_not_create_a_diagnostic_directory(bool bootstrap, bool data)
    {
        var directory = Path.Combine(Path.GetTempPath(), "pos-startup-no-evidence-" + Guid.NewGuid().ToString("N"));
        var args = new List<string>();
        if (bootstrap) args.Add("--e2e-bootstrap");
        if (data) args.Add("--e2e-data=" + directory);
        Assert.False(E2eStartupEvidence.TryRecord(args, new InvalidOperationException("synthetic-secret-message")));
        Assert.False(Directory.Exists(directory));
    }

    [Theory]
    [InlineData("")]
    [InlineData("relative-test-profile")]
    public void Invalid_data_paths_are_rejected_without_diagnostic_write(string data)
    {
        Assert.False(E2eStartupEvidence.TryRecord(["--e2e-bootstrap", "--e2e-data=" + data], new Exception()));
    }

    [Fact]
    public void Evidence_write_failure_is_nonthrowing_and_does_not_mutate_original_exception()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-startup-file-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(path, "existing-synthetic-data");
        var exception = new InvalidOperationException("synthetic-secret-message");
        Assert.False(E2eStartupEvidence.TryRecord(["--e2e-bootstrap", "--e2e-data=" + path], exception));
        Assert.Equal("existing-synthetic-data", File.ReadAllText(path));
        Assert.Equal("synthetic-secret-message", exception.Message);
        Assert.Empty(exception.Data);
    }

    [Fact]
    public void Diagnostic_uses_actual_frames_not_custom_exception_stack_text()
    {
        var directory = Path.Combine(Path.GetTempPath(), "pos-startup-stack-redaction-" + Guid.NewGuid().ToString("N"));
        var error = new SpoofedStackException();
        Assert.True(E2eStartupEvidence.TryRecord(["--e2e-bootstrap", "--e2e-data=" + directory], error));
        var evidence = File.ReadAllText(Path.Combine(directory, E2eStartupEvidence.FileName));
        Assert.DoesNotContain("synthetic-private-provider-payload", evidence);
        Assert.Contains(nameof(SpoofedStackException), evidence);
    }

    private sealed class SpoofedStackException : Exception
    {
        public override string StackTrace => "synthetic-private-provider-payload";
    }

    [Fact]
    public void Diagnostic_and_native_registration_are_Debug_only_and_never_handle_the_crash()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".git"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
        var helper = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "E2eStartupEvidence.cs"));
        Assert.StartsWith("#if DEBUG", helper);
        Assert.EndsWith("#endif\n", helper);
        var localAuthority = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "MauiProgram.LocalAuthority.cs"));
        var migrationGuard = localAuthority.IndexOf("if (E2eStartupEvidence.ShouldMigrateLegacyData(Environment.GetCommandLineArgs()))", StringComparison.Ordinal);
        Assert.True(migrationGuard >= 0);
        var debugMigration = localAuthority.IndexOf("StartupSafetyGuard.MigrateLegacyData(FileSystem.AppDataDirectory, dataDir);", migrationGuard, StringComparison.Ordinal);
        Assert.True(debugMigration > migrationGuard);
        var releaseFallback = localAuthority.IndexOf("#else", debugMigration, StringComparison.Ordinal);
        Assert.True(releaseFallback > debugMigration);
        var releaseMigration = localAuthority.IndexOf("StartupSafetyGuard.MigrateLegacyData(FileSystem.AppDataDirectory, dataDir);", debugMigration + 1, StringComparison.Ordinal);
        Assert.True(releaseMigration > releaseFallback);

        var native = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "Platforms", "Windows", "App.xaml.cs"));
        var registration = native.IndexOf("UnhandledException +=", StringComparison.Ordinal);
        Assert.True(registration > native.IndexOf("#if DEBUG", StringComparison.Ordinal));
        Assert.True(registration < native.IndexOf("#endif", StringComparison.Ordinal));
        Assert.DoesNotContain("Handled =", native);
        Assert.DoesNotContain("error.Message", helper);
        Assert.DoesNotContain("current.Message", helper);
    }

    private static Exception CaptureSyntheticFailure()
    {
        try { throw new ArgumentException("synthetic-secret-inner"); }
        catch (Exception inner)
        {
            try { throw new InvalidOperationException("synthetic-secret-message", inner); }
            catch (Exception error) { return error; }
        }
    }
}
