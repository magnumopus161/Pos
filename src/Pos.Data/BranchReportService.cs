using System.Text;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Writes and reads branch report files used for offline multi-branch head-office aggregation.
/// Files are plain UTF-8 JSON with a SHA-256 content hash; no cloud or network access is required.
/// </summary>
public sealed class BranchReportService(
    IDailyRevenueReportService reports,
    ISettingsStore settings,
    ICashLedgerStore? cashLedger = null,
    Func<DateTimeOffset>? now = null,
    string? defaultDirectory = null) : IBranchReportService
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);

    public async Task<string> ExportAsync(DateOnly from, DateOnly through, string? destinationDirectory = null, CancellationToken cancellationToken = default)
    {
        var filter = new DailyRevenueFilter(from, EndDate: through);
        filter.Validate();

        var report = await reports.GenerateAsync(filter);
        var identity = await settings.GetLocalStoreIdentityAsync();
        var cash = await BuildCashSummaryAsync(from, through, cancellationToken);
        var snapshot = BranchReportSnapshot.From(report, identity, Guid.NewGuid().ToString("N"), cash);
        var package = BranchReportSerializer.Create(snapshot);
        var json = BranchReportSerializer.Serialize(package);

        var directory = ResolveDirectory(destinationDirectory);
        Directory.CreateDirectory(directory);
        var fileName = $"pos-branch-{Slug(snapshot.Identity.StoreKey)}-{from:yyyyMMdd}-{through:yyyyMMdd}-{snapshot.ExportId[..8]}{BranchReportSerializer.FileExtension}";
        var path = Path.Combine(directory, fileName);
        var partialPath = path + ".partial-" + Guid.NewGuid().ToString("N");
        try
        {
            await File.WriteAllTextAsync(partialPath, json, new UTF8Encoding(false), cancellationToken);
            File.Move(partialPath, path, false);
            return path;
        }
        finally
        {
            if (File.Exists(partialPath)) File.Delete(partialPath);
        }
    }

    public async Task<BranchReportAggregate> ImportAsync(IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filePaths);
        var localIdentity = await settings.GetLocalStoreIdentityAsync();
        var expectedOrganization = OrganizationKey(localIdentity.OrganizationId, localIdentity.OrganizationName);
        if (expectedOrganization.Length == 0)
            throw new InvalidOperationException("Hãy cấu hình ID hoặc tên tổ chức local trước khi tổng hợp báo cáo chi nhánh.");
        var validations = new List<BranchReportValidation>(filePaths.Count);
        foreach (var path in filePaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                validations.Add(new(false, Error: $"Không tìm thấy file báo cáo: {Path.GetFileName(path)}"));
                continue;
            }

            if (new FileInfo(path).Length > BranchReportSerializer.MaximumBytes)
            {
                validations.Add(new(false, Error: $"File báo cáo vượt giới hạn 8 MB: {Path.GetFileName(path)}"));
                continue;
            }

            try
            {
                var json = await File.ReadAllTextAsync(path, cancellationToken);
                var validation = BranchReportSerializer.Parse(json);
                if (validation is { IsValid: true, Package: not null }
                    && !string.Equals(expectedOrganization,
                        OrganizationKey(validation.Package.Snapshot.Identity.OrganizationId, validation.Package.Snapshot.Identity.OrganizationName),
                        StringComparison.OrdinalIgnoreCase))
                    validation = new(false, Error: "File thuộc tổ chức khác; không được cộng chung.");
                validations.Add(validation.IsValid ? validation : validation with { Error = $"{Path.GetFileName(path)}: {validation.Error}" });
            }
            catch (IOException ex)
            {
                validations.Add(new(false, Error: $"{Path.GetFileName(path)}: {ex.Message}"));
            }
        }

        return BranchReportAggregator.Aggregate(validations);
    }

    private async Task<BranchReportCashSummary> BuildCashSummaryAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken)
    {
        if (cashLedger is null) return BranchReportCashSummary.Empty;
        var movements = await cashLedger.SearchAsync(from, through, cancellationToken: cancellationToken);
        decimal Sum(params CashMovementType[] types) => movements
            .Where(movement => types.Contains(movement.Type))
            .Sum(movement => movement.Amount);
        return new BranchReportCashSummary(
            Sum(CashMovementType.OpeningCash),
            Sum(CashMovementType.CashSale),
            Sum(CashMovementType.Change),
            Sum(CashMovementType.PaidIn),
            Sum(CashMovementType.PaidOut),
            Sum(CashMovementType.CashRefund),
            movements.Sum(movement => movement.ExpectedCashDelta));
    }

    private string ResolveDirectory(string? destinationDirectory)
    {
        if (!string.IsNullOrWhiteSpace(destinationDirectory)) return destinationDirectory.Trim();
        if (!string.IsNullOrWhiteSpace(defaultDirectory)) return defaultDirectory;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeansAndBills", "POS", "branch-reports");
    }

    private static string OrganizationKey(string id, string name) =>
        !string.IsNullOrWhiteSpace(id) ? id.Trim() : name.Trim();

    private static string Slug(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
            builder.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-');
        var slug = builder.ToString().Trim('-');
        return slug.Length == 0 ? "store" : slug.Length > 40 ? slug[..40] : slug;
    }
}
