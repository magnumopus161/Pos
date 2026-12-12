using System.Text.RegularExpressions;

namespace Pos.Core;

public sealed record DocumentationGateResult(bool Passed, IReadOnlyList<string> Errors, int FeatureGuideCount, int EnvironmentKeyCount);

public static partial class DocumentationGateEvaluator
{
    public static readonly IReadOnlyList<string> RequiredDocuments =
    [
        "docs/README.md",
        "docs/user/CASHIER-GUIDE.md",
        "docs/user/SERVICE-GUIDE.md",
        "docs/user/MANAGER-GUIDE.md",
        "docs/user/OWNER-GUIDE.md",
        "docs/user/TRAINING-AND-HANDOVER.md",
        "docs/testing/README.md",
        "docs/deployment/INSTALL-WINDOWS.md",
        "docs/deployment/CONFIGURATION.md",
        "docs/deployment/UPDATE-ROLLBACK.md",
        "docs/deployment/BACKUP-RESTORE.md",
        "docs/deployment/HARDWARE-COMPATIBILITY.md",
        "docs/deployment/GO-LIVE-CHECKLIST.md",
        "docs/support/RUNBOOKS.md",
        "docs/support/DIAGNOSTIC-BUNDLE.md",
        "docs/release/RELEASE-CHECKLIST.md",
        "docs/release/KNOWN-ISSUES.md"
    ];

    // Documentation is written in English; the Vietnamese headings remain accepted so historical guides and
    // external translations still validate. Each entry lists the accepted spellings for one required section.
    private static readonly string[][] RequiredGuideSections =
    [
        ["## How to use this checklist", "## Cách dùng checklist"],
        ["## Scope", "## Phạm vi"],
        ["## Prerequisites", "## Điều kiện tiên quyết"],
        ["## Test data", "## Dữ liệu kiểm thử"],
        ["## Cases", "## Case table", "## Test cases", "## Kịch bản kiểm thử"],
        ["## Related impact", "## Ảnh hưởng liên quan"],
        ["## Cleanup", "## Dọn dẹp"],
        ["## Automated test mapping"],
        ["## Manual evidence", "## Bằng chứng thủ công"],
        ["## Known limitations", "## Giới hạn đã biết"]
    ];

    private static readonly string[] ManualStatuses =
    [
        "PASS", "FAIL", "BLOCKED", "NOT RUN", "RETEST REQUIRED"
    ];

    public static DocumentationGateResult Evaluate(string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var root = Path.GetFullPath(repositoryRoot);
        var errors = new List<string>();

        foreach (var relativePath in RequiredDocuments)
            if (!File.Exists(Resolve(root, relativePath)))
                errors.Add($"Required document is missing: {relativePath}");

        var featureDirectory = Resolve(root, "docs/testing/features");
        var guides = Directory.Exists(featureDirectory)
            ? Directory.GetFiles(featureDirectory, "US-*.md", SearchOption.TopDirectoryOnly)
            : [];

        var removedFeatureGuideNumbers = new HashSet<int> { 3, 12 };
        for (var number = 1; number <= 30; number++)
        {
            if (removedFeatureGuideNumbers.Contains(number)) continue;
            var prefix = $"US-{number:00}-";
            var matches = guides.Where(path => Path.GetFileName(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
            {
                errors.Add($"Expected exactly one feature guide with prefix {prefix}; found {matches.Length}.");
                continue;
            }
        }

        foreach (var guide in guides)
            ValidateFeatureGuide(root, guide, errors);

        ValidateLinks(root, errors);
        var environmentKeyCount = ValidateEnvironmentCatalog(root, errors);
        ValidateSecretExamples(root, errors);
        return new DocumentationGateResult(errors.Count == 0, errors, guides.Length, environmentKeyCount);
    }

    private static void ValidateFeatureGuide(string root, string path, List<string> errors)
    {
        var relative = Relative(root, path);
        var text = File.ReadAllText(path);
        foreach (var field in new[] { "**Capability:**", "**Applies to:**", "**Schema:**", "**Owner:**", "**Last verified:**" })
            if (!text.Contains(field, StringComparison.Ordinal))
                errors.Add($"{relative}: missing metadata field {field}");
        foreach (var alternatives in RequiredGuideSections)
            if (!alternatives.Any(heading => text.Contains(heading, StringComparison.Ordinal)))
                errors.Add($"{relative}: missing section '{alternatives[0]}' (or '{string.Join("' / '", alternatives.Skip(1))}').");
        foreach (var scenario in new[] { "Happy path", "Invalid/boundary", "Disabled/unavailable", "Permission denial", "Restart/offline", "Failure/retry/recovery" })
            if (!text.Contains(scenario, StringComparison.OrdinalIgnoreCase))
                errors.Add($"{relative}: missing scenario '{scenario}'.");

        // English guides write "| Status | … | Evidence / issue |", so the column check is case-insensitive.
        var hasStatusColumn = text.Contains("| Trạng thái |", StringComparison.OrdinalIgnoreCase)
            || text.Contains("| Status |", StringComparison.OrdinalIgnoreCase);
        if (!text.Contains("| ID |", StringComparison.OrdinalIgnoreCase) ||
            !hasStatusColumn ||
            !text.Contains("| Evidence / Issue |", StringComparison.OrdinalIgnoreCase))
            errors.Add($"{relative}: manual scenarios must use a per-case checklist with ID, Trạng thái, and Evidence / Issue columns.");

        var expectedPrefix = Path.GetFileName(path)[3..5];
        var caseRows = ManualCaseRowRegex().Matches(text);
        if (caseRows.Count == 0)
            errors.Add($"{relative}: manual checklist has no test case rows (expected IDs such as US{expectedPrefix}-01).");
        foreach (Match row in caseRows)
        {
            if (!row.Groups[1].Value.Equals(expectedPrefix, StringComparison.Ordinal))
                errors.Add($"{relative}: test case '{row.Groups[0].Value.Trim()}' does not match guide US-{expectedPrefix}.");
            var status = row.Groups[3].Value.Trim();
            if (!ManualStatuses.Contains(status, StringComparer.Ordinal))
                errors.Add($"{relative}: test case US{row.Groups[1].Value}-{row.Groups[2].Value} has invalid status '{status}'.");
        }
    }

    private static void ValidateLinks(string root, List<string> errors)
    {
        var docsRoot = Resolve(root, "docs");
        if (!Directory.Exists(docsRoot)) return;
        foreach (var path in Directory.GetFiles(docsRoot, "*.md", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(path);
            foreach (Match match in MarkdownLinkRegex().Matches(text))
            {
                var target = match.Groups[1].Value.Trim();
                if (target.Length == 0 || target.StartsWith('#') || Uri.TryCreate(target, UriKind.Absolute, out _)) continue;
                var cleanTarget = Uri.UnescapeDataString(target.Split('#')[0].Replace('/', Path.DirectorySeparatorChar));
                var destination = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, cleanTarget));
                if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase) || (!File.Exists(destination) && !Directory.Exists(destination)))
                    errors.Add($"{Relative(root, path)}: broken local link '{target}'.");
            }
        }
    }

    private static int ValidateEnvironmentCatalog(string root, List<string> errors)
    {
        var catalogPath = Resolve(root, "docs/deployment/CONFIGURATION.md");
        if (!File.Exists(catalogPath)) return 0;
        var catalog = File.ReadAllText(catalogPath);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var sourceRoot in new[] { "src", "tests" })
        {
            var directory = Resolve(root, sourceRoot);
            if (!Directory.Exists(directory)) continue;
            foreach (var path in Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories))
                foreach (Match match in EnvironmentKeyRegex().Matches(File.ReadAllText(path)))
                    keys.Add(match.Groups[1].Value);
        }
        var scriptsDirectory = Resolve(root, "scripts");
        if (Directory.Exists(scriptsDirectory))
            foreach (var path in Directory.GetFiles(scriptsDirectory, "*.ps1", SearchOption.AllDirectories))
                foreach (Match match in PowerShellEnvironmentKeyRegex().Matches(File.ReadAllText(path)))
                    keys.Add(match.Groups[1].Value);
        foreach (var key in keys)
            if (!catalog.Contains($"`{key}`", StringComparison.Ordinal))
                errors.Add($"Environment key '{key}' is used in code but absent from docs/deployment/CONFIGURATION.md.");
        return keys.Count;
    }

    private static void ValidateSecretExamples(string root, List<string> errors)
    {
        var docsRoot = Resolve(root, "docs");
        if (!Directory.Exists(docsRoot)) return;
        foreach (var path in Directory.GetFiles(docsRoot, "*.md", SearchOption.AllDirectories))
            if (UnsafeSecretRegex().IsMatch(File.ReadAllText(path)))
                errors.Add($"{Relative(root, path)}: contains a suspicious literal secret assignment.");
    }

    private static string Resolve(string root, string relative) => Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    [GeneratedRegex(@"(?m)^\|\s*US(\d{2})-(\d{2,})\s*\|.*?\|\s*(PASS|FAIL|BLOCKED|NOT RUN|RETEST REQUIRED)(?:\s+—[^|]+)?\s*\|\s*[^|]*\|\s*$")]
    private static partial Regex ManualCaseRowRegex();

    [GeneratedRegex(@"\[[^\]]+\]\(([^)]+)\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex("Environment\\.GetEnvironmentVariable\\(\\s*\"([A-Z][A-Z0-9_]+)\"")]
    private static partial Regex EnvironmentKeyRegex();

    [GeneratedRegex(@"\$env:(POS_[A-Z0-9_]+)", RegexOptions.IgnoreCase)]
    private static partial Regex PowerShellEnvironmentKeyRegex();

    [GeneratedRegex(@"(?im)^\s*(POS_[A-Z0-9_]*(?:TOKEN|SECRET|PASSWORD)[A-Z0-9_]*)\s*=\s*(?!<|\$|%|unset\b|empty\b|____)[^\s`]{8,}\s*$")]
    private static partial Regex UnsafeSecretRegex();
}
