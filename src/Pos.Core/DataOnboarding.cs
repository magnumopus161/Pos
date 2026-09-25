using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Pos.Core;

public enum DataImportModule { Category, Product, Option, Customer, Ingredient, OpeningStock, Supplier }
public enum ImportDuplicatePolicy { Reject, Skip, Update }
public enum ImportRowAction { Create, Update, Skip, Invalid }
public enum ImportBatchStatus { Committed, RolledBack, RollbackBlocked }
public enum OnboardingCheckState { Ready, NeedsAttention, Optional }

public sealed record CsvImportRow(int Number, IReadOnlyDictionary<string, string> Values);
public sealed record CsvImportDocument(int Version, DataImportModule Module, IReadOnlyList<string> Headers, IReadOnlyList<CsvImportRow> Rows);
public sealed record ImportRowPreview(int RowNumber, string StableKey, ImportRowAction Action, string Message);
public sealed record DataImportPreview(
    DataImportModule Module,
    ImportDuplicatePolicy DuplicatePolicy,
    string Fingerprint,
    IReadOnlyList<ImportRowPreview> Rows,
    IReadOnlyList<string> GlobalErrors)
{
    public bool CanCommit => GlobalErrors.Count == 0 && Rows.Count > 0 && Rows.All(row => row.Action != ImportRowAction.Invalid);
    public int CreateCount => Rows.Count(row => row.Action == ImportRowAction.Create);
    public int UpdateCount => Rows.Count(row => row.Action == ImportRowAction.Update);
    public int SkipCount => Rows.Count(row => row.Action == ImportRowAction.Skip);
    public int ErrorCount => Rows.Count(row => row.Action == ImportRowAction.Invalid) + GlobalErrors.Count;
}

public sealed record DataImportBatch(
    string Id,
    DataImportModule Module,
    ImportDuplicatePolicy DuplicatePolicy,
    string FileName,
    string FileSha256,
    int CreatedCount,
    int UpdatedCount,
    int SkippedCount,
    string ActorId,
    string ActorName,
    DateTimeOffset CreatedAt,
    ImportBatchStatus Status,
    DateTimeOffset? RolledBackAt = null,
    string? RollbackMessage = null);

public sealed record ImportRollbackResult(bool Success, string Message);
public sealed record OnboardingCheck(string Code, string Label, OnboardingCheckState State, string Detail, string ActionPath, bool Required = true);
public sealed record OnboardingChecklist(IReadOnlyList<OnboardingCheck> Checks, DateTimeOffset? ConfirmedAt = null, string? ConfirmedBy = null)
{
    public bool CanGoLive => Checks.Where(check => check.Required).All(check => check.State == OnboardingCheckState.Ready);
}

public sealed record OnboardingProgress(
    string CurrentStepCode,
    DateTimeOffset? StartedAt = null,
    DateTimeOffset? UpdatedAt = null,
    string? UpdatedBy = null);

public static class OnboardingWizardSteps
{
    public static readonly IReadOnlyList<string> All =
        ["seller-vat", "users", "payment", "printer", "backup", "catalog", "inventory", "summary"];

    public static bool Contains(string code) => All.Contains(code, StringComparer.Ordinal);
}

public interface IDataImportFaultInjector
{
    void BeforeApply(DataImportModule module, int rowNumber);
}

public interface IDataOnboardingService
{
    string Template(DataImportModule module);
    Task<DataImportPreview> PreviewAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string csv, CancellationToken cancellationToken = default);
    Task<DataImportBatch> CommitAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string fileName, string csv, string expectedFingerprint, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DataImportBatch>> BatchesAsync(CancellationToken cancellationToken = default);
    Task<ImportRollbackResult> RollbackAsync(string batchId, CancellationToken cancellationToken = default);
    Task<OnboardingChecklist> ChecklistAsync(CancellationToken cancellationToken = default);
    Task<OnboardingChecklist> ConfirmGoLiveAsync(CancellationToken cancellationToken = default);
    Task BeginFirstRunAsync(CancellationToken cancellationToken = default);
    Task<bool> FirstRunPendingAsync(CancellationToken cancellationToken = default);
    Task<OnboardingProgress> ProgressAsync(CancellationToken cancellationToken = default);
    Task<OnboardingProgress> SetCurrentStepAsync(string stepCode, CancellationToken cancellationToken = default);
}

public static class DataImportCsv
{
    public const int CurrentVersion = 1;

    public static CsvImportDocument Parse(string csv, DataImportModule expectedModule)
    {
        if (string.IsNullOrWhiteSpace(csv)) throw new InvalidOperationException("File CSV trống.");
        if (Encoding.UTF8.GetByteCount(csv) > 10 * 1024 * 1024) throw new InvalidOperationException("File CSV vượt quá giới hạn 10 MB.");
        var records = ParseRecords(csv.TrimStart('\uFEFF'));
        if (records.Count > 10_002) throw new InvalidOperationException("CSV vượt quá giới hạn 10.000 dòng dữ liệu.");
        if (records.Count < 2) throw new InvalidOperationException("CSV thiếu metadata hoặc dòng tiêu đề.");
        var metadata = records[0];
        if (metadata.Count != 3 || !string.Equals(metadata[0].Trim(), "#beans-and-bills-import", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(metadata[1].Trim().TrimStart('v', 'V'), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            throw new InvalidOperationException("Metadata phải có dạng #beans-and-bills-import,1,module.");
        if (version != CurrentVersion) throw new InvalidOperationException($"Template version {version} không được hỗ trợ. Phiên bản hiện tại là {CurrentVersion}.");
        if (!Enum.TryParse<DataImportModule>(metadata[2].Trim(), true, out var module) || module != expectedModule)
            throw new InvalidOperationException($"File không thuộc module {expectedModule}.");

        var headers = records[1].Select(NormalizeHeader).ToList();
        if (headers.Count == 0 || headers.Any(string.IsNullOrWhiteSpace) || headers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != headers.Count)
            throw new InvalidOperationException("Dòng tiêu đề CSV có cột trống hoặc trùng.");
        var rows = new List<CsvImportRow>();
        for (var index = 2; index < records.Count; index++)
        {
            var fields = records[index];
            if (fields.All(string.IsNullOrWhiteSpace)) continue;
            if (fields.Count != headers.Count) throw new InvalidOperationException($"Dòng {index + 1} có {fields.Count} cột, cần {headers.Count} cột.");
            if (fields.Any(field => field.Length > 4096)) throw new InvalidOperationException($"Dòng {index + 1} có giá trị vượt quá 4.096 ký tự.");
            rows.Add(new(index + 1, headers.Select((header, column) => (header, value: fields[column].Trim()))
                .ToDictionary(item => item.header, item => item.value, StringComparer.OrdinalIgnoreCase)));
        }
        if (rows.Count == 0) throw new InvalidOperationException("CSV không có dòng dữ liệu.");
        return new(version, module, headers, rows);
    }

    public static string Fingerprint(DataImportModule module, ImportDuplicatePolicy policy, string csv) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{CurrentVersion}|{module}|{policy}|{csv.TrimStart('\uFEFF')}")));

    public static string Template(DataImportModule module) => module switch
    {
        DataImportModule.Category => "#beans-and-bills-import,1,category\r\nkey,name,active\r\ndrink,Đồ uống,true\r\n",
        DataImportModule.Product => "#beans-and-bills-import,1,product\r\nkey,name,price,category_key,available\r\ncoffee,Cà phê đen,30000,drink,true\r\n",
        DataImportModule.Option => "#beans-and-bills-import,1,option\r\ngroup_key,group_name,mode,min_selections,max_selections,value_key,value_name,price_adjustment,available\r\nsize,Kích cỡ,Single,1,1,large,Lớn,5000,true\r\n",
        DataImportModule.Customer => "#beans-and-bills-import,1,customer\r\nkey,phone,name,tier,email,birthday,note,active\r\ncustomer-001,0901234567,Nguyễn An,Thành viên,,1990-05-20,,true\r\n",
        DataImportModule.Ingredient => "#beans-and-bills-import,1,ingredient\r\nkey,name,unit,group,minimum_stock,active\r\ncoffee-bean,Hạt cà phê,g,Nguyên liệu,1000,true\r\n",
        DataImportModule.OpeningStock => "#beans-and-bills-import,1,openingstock\r\nkey,ingredient_key,quantity,unit_cost\r\nopening-coffee,coffee-bean,5000,250\r\n",
        DataImportModule.Supplier => "#beans-and-bills-import,1,supplier\r\nkey,name,phone,email,address,note,active\r\nsupplier-001,Nhà cung cấp A,0901234567,sales@example.com,,,true\r\n",
        _ => throw new ArgumentOutOfRangeException(nameof(module)),
    };

    private static string NormalizeHeader(string value) => value.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');

    private static List<List<string>> ParseRecords(string csv)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var index = 0; index < csv.Length; index++)
        {
            var character = csv[index];
            if (quoted)
            {
                if (character == '"' && index + 1 < csv.Length && csv[index + 1] == '"') { field.Append('"'); index++; }
                else if (character == '"') quoted = false;
                else field.Append(character);
                continue;
            }
            if (character == '"')
            {
                if (field.Length != 0) throw new InvalidOperationException("Dấu nháy CSV không hợp lệ.");
                quoted = true;
            }
            else if (character == ',') { record.Add(field.ToString()); field.Clear(); }
            else if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < csv.Length && csv[index + 1] == '\n') index++;
                record.Add(field.ToString()); field.Clear(); records.Add(record); record = [];
            }
            else field.Append(character);
        }
        if (quoted) throw new InvalidOperationException("Dấu nháy CSV chưa đóng.");
        if (field.Length > 0 || record.Count > 0) { record.Add(field.ToString()); records.Add(record); }
        return records;
    }
}
