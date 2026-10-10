using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Pos.E2E.Tests;

/// <summary>Source-only diagnostic safety contracts; no device, browser or native process is launched.</summary>
[TestFixture]
[Category("AndroidHarnessContract")]
public sealed class E2eLanDiscoveryEvidenceContractTests
{
    [Test]
    public void Evidence_is_compiled_only_for_Debug_Android_and_exact_dedicated_package()
    {
        var source = Source("src/Pos.App/E2eLanDiscoveryEvidence.cs");
        Assert.That(source, Does.StartWith("#if DEBUG && ANDROID"));
        Assert.That(source.TrimEnd(), Does.EndWith("#endif"));
        Assert.That(source, Does.Contain("private const string TestPackage = \"com.beansandbills.pos.lane2e\";"));
        Assert.That(source, Does.Contain("AppInfo.Current.PackageName, TestPackage, StringComparison.Ordinal"));
        Assert.That(source, Does.Contain("private const string Tag = \"PosLanDiscoveryE2E\";"));
        Assert.That(Regex.Matches(source, "if \\(!IsDedicatedPackage\\(\\)\\) return;").Count, Is.EqualTo(3));
        Assert.That(source, Does.Not.Contain("Environment.GetEnvironmentVariable"));
        Assert.That(source, Does.Not.Contain("Preferences."));
        Assert.That(source, Does.Not.Contain("SecureStorage"));
    }

    [Test]
    public void Payload_is_limited_to_bounded_counts_enums_and_redacted_error_identity()
    {
        var source = Source("src/Pos.App/E2eLanDiscoveryEvidence.cs");
        var payloads = Regex.Matches(source, "TryLog\\(\\$\"([^\"\\r\\n]*)\"\\);");
        Assert.That(payloads.Count, Is.EqualTo(3), "All log payloads must be enumerated by this contract.");
        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "sample.Length", "interfaces.Length > MaximumSampledInterfaces", "up", "wireless", "ethernet",
            "unknown", "other", "stableWifi", "unknownStableWifi", "privateV4", "usableMask", "targets",
            "(int)result.Status", "Math.Clamp(result.Candidates.Count, 0, LanDiscovery.MaximumCandidates)",
            "stage", "error.GetType().Name", "error.HResult:X8"
        };
        foreach (Match payload in payloads)
        foreach (Match field in Regex.Matches(payload.Groups[1].Value, "\\{([^}]+)\\}"))
            Assert.That(allowed.Contains(field.Groups[1].Value), Is.True,
                "Only approved counter/enum/type expressions may enter diagnostic payloads.");
        Assert.That(source, Does.Contain("private const int MaximumSampledInterfaces = 32;"));
        Assert.That(source, Does.Contain("UnicastAddresses.Take(32)"));
        Assert.That(source, Does.Contain("LanDiscovery.GetBroadcastTargets(LanNetworkPolicy.IsPrivateOrLoopback).Count"));
        Assert.That(source, Does.Contain("TryRecordError(\"before\", error)"));
        Assert.That(source, Does.Contain("TryRecordError(\"after\", error)"));
        Assert.That(source, Does.Not.Contain("error.Message"));
        Assert.That(source, Does.Not.Contain("error.StackTrace"));
        Assert.That(source, Does.Not.Contain("error.ToString()"));
        Assert.That(source, Does.Not.Contain("File.Write"));
    }

    [Test]
    public void Page_observes_existing_discovery_without_changing_result_or_cancellation()
    {
        var page = Source("src/Pos.App/Components/Pages/ConnectServer.razor");
        Assert.That(page, Does.Contain("#if DEBUG && ANDROID\n            E2eLanDiscoveryEvidence.BeforeSnapshot();\n#endif"));
        Assert.That(page, Does.Contain("#if DEBUG && ANDROID\n            E2eLanDiscoveryEvidence.AfterResult(result);\n#endif"));
        Assert.That(page.IndexOf("E2eLanDiscoveryEvidence.BeforeSnapshot();", StringComparison.Ordinal),
            Is.LessThan(page.IndexOf("var result = await LanDiscovery.DiscoverAsync", StringComparison.Ordinal)));
        Assert.That(page.IndexOf("E2eLanDiscoveryEvidence.AfterResult(result);", StringComparison.Ordinal),
            Is.LessThan(page.IndexOf("_candidates = result.Candidates;", StringComparison.Ordinal)));
        Assert.That(page, Does.Contain("LanNetworkPolicy.IsPrivateOrLoopback, cancellationToken: _stop.Token"));
        Assert.That(page, Does.Contain("catch (OperationCanceledException) when (_stop.IsCancellationRequested)"));
    }

    private static string Source(string relative)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(candidate)) return File.ReadAllText(candidate).Replace("\r\n", "\n");
        }
        throw new FileNotFoundException("Repository source was not found for source-contract inspection.", relative);
    }
}
