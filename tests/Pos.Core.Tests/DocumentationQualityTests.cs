using Pos.Core;

namespace Pos.Core.Tests;

public sealed class DocumentationQualityTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-doc-gate-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Complete_contract_passes_and_discovers_environment_keys()
    {
        ArrangeCompleteRepository();

        var result = DocumentationGateEvaluator.Evaluate(_root);

        Assert.True(result.Passed, string.Join(Environment.NewLine, result.Errors));
        Assert.Equal(30, result.FeatureGuideCount);
        Assert.Equal(2, result.EnvironmentKeyCount);
    }

    [Fact]
    public void Missing_guide_section_broken_link_and_undocumented_key_fail_actionably()
    {
        ArrangeCompleteRepository();
        var guide = Path.Combine(_root, "docs", "testing", "features", "US-05-CAPABILITY.md");
        // "## Cleanup" is a valid English heading, so drop a section that has no accepted spelling instead.
        File.WriteAllText(guide, File.ReadAllText(guide).Replace("## Automated test mapping", "## Removed section", StringComparison.Ordinal));
        File.AppendAllText(Path.Combine(_root, "docs", "README.md"), "\n[broken](missing.md)\n");
        File.WriteAllText(Path.Combine(_root, "src", "New.cs"), "Environment.GetEnvironmentVariable(\"POS_NEW_SECRET\");");

        var result = DocumentationGateEvaluator.Evaluate(_root);

        Assert.False(result.Passed);
        Assert.Contains(result.Errors, error => error.Contains("US-05") && error.Contains("Automated test mapping"));
        Assert.Contains(result.Errors, error => error.Contains("broken local link") && error.Contains("missing.md"));
        Assert.Contains(result.Errors, error => error.Contains("POS_NEW_SECRET") && error.Contains("absent"));
    }

    [Fact]
    public void Guide_without_per_case_progress_columns_fails()
    {
        ArrangeCompleteRepository();
        var guide = Path.Combine(_root, "docs", "testing", "features", "US-05-CAPABILITY.md");
        File.WriteAllText(guide, File.ReadAllText(guide)
            .Replace("| ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |", "| Loại | Các bước | Kết quả bắt buộc |", StringComparison.Ordinal)
            .Replace("|---|---|---|---|---|---|", "|---|---|---|", StringComparison.Ordinal)
            .Replace("| US05-01 | Happy path | Run the scenario. | Expected result. | NOT RUN | ____ |", "| Happy path | Run the scenario. | Expected result. |", StringComparison.Ordinal));

        var result = DocumentationGateEvaluator.Evaluate(_root);

        Assert.False(result.Passed);
        Assert.Contains(result.Errors, error => error.Contains("US-05") && error.Contains("per-case checklist"));
    }

    [Fact]
    public void Suspicious_literal_secret_assignment_fails()
    {
        ArrangeCompleteRepository();
        File.AppendAllText(Path.Combine(_root, "docs", "README.md"), "\nPOS_PROVIDER_TOKEN=actual-secret-value\n");

        var result = DocumentationGateEvaluator.Evaluate(_root);

        Assert.Contains(result.Errors, error => error.Contains("suspicious literal secret"));
    }

    private void ArrangeCompleteRepository()
    {
        foreach (var document in DocumentationGateEvaluator.RequiredDocuments)
            Write(document, "# Document\n");
        Write("docs/deployment/CONFIGURATION.md", "# Configuration\n\n| Key | Value |\n|---|---|\n| `POS_TEST_KEY` | test only |\n| `POS_SCRIPT_KEY` | test only |\n");
        Write("src/Config.cs", "Environment.GetEnvironmentVariable(\"POS_TEST_KEY\");");
        Write("scripts/test.ps1", "$value = $env:POS_SCRIPT_KEY\n");
        for (var number = 1; number <= 30; number++)
            Write($"docs/testing/features/US-{number:00}-CAPABILITY.md", Guide(number));
    }

    private static string Guide(int number) => $"""
        # US-{number:00}

        **Capability:** Capability {number} · **Applies to:** current build · **Schema:** 1 · **Owner:** QA · **Last verified:** Not independently verified

        ## Cách dùng checklist
        Điền thông tin lượt chạy và trạng thái từng case.
        | App version/commit | Database/profile | Tester | Ngày giờ |
        |---|---|---|---|
        | ____ | ____ | ____ | ____ |
        ## Phạm vi
        Scope.
        ## Điều kiện tiên quyết
        Preconditions.
        ## Dữ liệu kiểm thử
        Synthetic data.
        ## Kịch bản kiểm thử
        | ID | Nhóm | Các bước ngắn gọn | Kết quả mong đợi | Trạng thái | Evidence / Issue |
        |---|---|---|---|---|---|
        | US{number:00}-01 | Happy path | Run the scenario. | Expected result. | NOT RUN | ____ |
        | US{number:00}-02 | Invalid/boundary | Run invalid values. | Validation. | NOT RUN | ____ |
        | US{number:00}-03 | Disabled/unavailable | Disable dependency. | Unavailable safely. | NOT RUN | ____ |
        | US{number:00}-04 | Permission denial | Use restricted account. | Access denied. | NOT RUN | ____ |
        | US{number:00}-05 | Restart/offline | Restart offline. | State persists. | NOT RUN | ____ |
        | US{number:00}-06 | Failure/retry/recovery | Retry failure. | No duplication. | NOT RUN | ____ |
        ## Ảnh hưởng liên quan
        Effects.
        ## Dọn dẹp
        Cleanup.
        ## Automated test mapping
        Mapping.
        ## Bằng chứng thủ công
        Tester: ____
        ## Giới hạn đã biết
        None recorded.
        """;

    private void Write(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
