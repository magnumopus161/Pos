using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pos.Core;

if (args.Length is < 1 or > 2)
{
    Console.Error.WriteLine("Usage: Pos.ReleaseGate <evidence.json> [output-directory]");
    return 64;
}

var evidencePath = Path.GetFullPath(args[0]);
var outputDirectory = Path.GetFullPath(args.Length == 2 ? args[1] : Path.GetDirectoryName(evidencePath)!);
var jsonOptions = new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true,
    WriteIndented = true,
    Converters = { new JsonStringEnumConverter() }
};

try
{
    var candidate = JsonSerializer.Deserialize<ReleaseCandidateEvidence>(await File.ReadAllTextAsync(evidencePath), jsonOptions)
        ?? throw new InvalidDataException("Evidence document is empty.");
    candidate = candidate with
    {
        Evidence = (candidate.Evidence ?? []).Select(item => VerifyArtifact(item, evidencePath)).ToArray()
    };
    var decision = ReleaseGateEvaluator.Evaluate(candidate);
    Directory.CreateDirectory(outputDirectory);

    var report = new
    {
        candidate.SchemaVersion,
        candidate.Commit,
        candidate.EvaluatedAt,
        decision.Status,
        decision.IsGo,
        decision.Blockers,
        Evidence = candidate.Evidence
    };
    await File.WriteAllTextAsync(Path.Combine(outputDirectory, "release-decision.json"), JsonSerializer.Serialize(report, jsonOptions));

    var markdown = new List<string>
    {
        "# Release gate decision",
        "",
        $"- **Status:** {decision.Status}",
        $"- **Commit:** `{candidate.Commit}`",
        $"- **Evaluated:** {candidate.EvaluatedAt:O}",
        "",
        "## Blockers",
        ""
    };
    markdown.AddRange(decision.Blockers.Count == 0 ? ["None."] : decision.Blockers.Select(blocker => $"- {blocker}"));
    await File.WriteAllLinesAsync(Path.Combine(outputDirectory, "release-decision.md"), markdown);

    Console.WriteLine($"Release decision: {decision.Status}");
    foreach (var blocker in decision.Blockers)
        Console.WriteLine($"- {blocker}");
    return decision.IsGo ? 0 : 2;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
{
    Console.Error.WriteLine($"Release evidence is invalid: {exception.Message}");
    return 65;
}

static ReleaseEvidenceItem VerifyArtifact(ReleaseEvidenceItem item, string evidencePath)
{
    if (item.Status != ReleaseEvidenceStatus.Passed || string.IsNullOrWhiteSpace(item.Artifact))
        return item with { ArtifactIntegrityError = null };

    var baseDirectory = Path.GetDirectoryName(evidencePath)!;
    var artifactPath = Path.IsPathRooted(item.Artifact)
        ? item.Artifact
        : Path.GetFullPath(Path.Combine(baseDirectory, item.Artifact));
    if (!File.Exists(artifactPath))
        return FailIntegrity(item, $"artifact file does not exist at '{artifactPath}'");

    using var stream = File.OpenRead(artifactPath);
    var actualHash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    if (!string.Equals(actualHash, item.ArtifactSha256, StringComparison.OrdinalIgnoreCase))
        return FailIntegrity(item, "artifact SHA-256 does not match");

    return item with { ArtifactIntegrityError = null };
}

static ReleaseEvidenceItem FailIntegrity(ReleaseEvidenceItem item, string reason) => item with
{
    Status = ReleaseEvidenceStatus.Failed,
    ArtifactIntegrityError = reason,
    Details = string.IsNullOrWhiteSpace(item.Details) ? $"integrity: {reason}" : $"{item.Details}; integrity: {reason}"
};
