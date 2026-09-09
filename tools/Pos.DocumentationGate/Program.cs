using System.Text.Json;
using Pos.Core;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: Pos.DocumentationGate <repository-root> [output-directory]");
    return 64;
}

try
{
    var root = Path.GetFullPath(args[0]);
    var output = Path.GetFullPath(args.Length == 2 ? args[1] : Path.Combine(root, "artifacts", "documentation-gate"));
    var result = DocumentationGateEvaluator.Evaluate(root);
    Directory.CreateDirectory(output);
    var payload = new
    {
        Status = result.Passed ? "Passed" : "Failed",
        RecordedAt = DateTimeOffset.UtcNow,
        Commit = TryReadCommit(root),
        result.FeatureGuideCount,
        result.EnvironmentKeyCount,
        result.Errors
    };
    await File.WriteAllTextAsync(Path.Combine(output, "documentation-evidence.json"),
        JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    await File.WriteAllLinesAsync(Path.Combine(output, "documentation-evidence.md"),
    [
        "# Documentation gate evidence", "", $"- **Status:** {payload.Status}",
        $"- **Commit:** `{payload.Commit}`", $"- **Feature guides:** {result.FeatureGuideCount}",
        $"- **Environment keys:** {result.EnvironmentKeyCount}", "", "## Findings", "",
        .. result.Errors.Count == 0 ? ["None."] : result.Errors.Select(error => $"- {error}")
    ]);
    Console.WriteLine($"Documentation gate: {payload.Status} ({result.FeatureGuideCount} guides, {result.EnvironmentKeyCount} environment keys)");
    foreach (var error in result.Errors) Console.WriteLine($"- {error}");
    return result.Passed ? 0 : 2;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Documentation gate could not run: {exception.Message}");
    return 65;
}

static string TryReadCommit(string root)
{
    try
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", "rev-parse HEAD")
        {
            WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        });
        process?.WaitForExit(5000);
        return process?.ExitCode == 0 ? process.StandardOutput.ReadToEnd().Trim() : "UNKNOWN";
    }
    catch { return "UNKNOWN"; }
}
