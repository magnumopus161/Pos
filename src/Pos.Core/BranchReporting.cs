using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

/// <summary>
/// Offline multi-branch reporting: a branch exports a tamper-evident period report file and the
/// head office imports many branch files to view aggregated totals. No cloud or realtime sync is involved.
/// </summary>
public sealed record BranchReportIdentity(
    string OrganizationId,
    string OrganizationName,
    string StoreId,
    string StoreCode,
    string StoreName,
    string DeviceId)
{
    public static BranchReportIdentity From(LocalStoreIdentity identity) => new(
        identity.OrganizationId, identity.OrganizationName, identity.StoreId, identity.StoreCode, identity.StoreName, identity.DeviceId);

    public BranchReportIdentity Validate()
    {
        if (string.IsNullOrWhiteSpace(OrganizationId) && string.IsNullOrWhiteSpace(OrganizationName))
            throw new InvalidOperationException("Báo cáo chi nhánh cần ID hoặc tên tổ chức.");
        if (string.IsNullOrWhiteSpace(StoreId) && string.IsNullOrWhiteSpace(StoreCode) && string.IsNullOrWhiteSpace(StoreName))
            throw new InvalidOperationException("Báo cáo chi nhánh cần Store ID, mã chi nhánh hoặc tên chi nhánh.");
        return this with
        {
            OrganizationId = OrganizationId.Trim(),
            OrganizationName = OrganizationName.Trim(),
            StoreId = StoreId.Trim(),
            StoreCode = StoreCode.Trim(),
            StoreName = StoreName.Trim(),
            DeviceId = DeviceId.Trim()
        };
    }

    public string StoreKey => !string.IsNullOrWhiteSpace(StoreId) ? StoreId : !string.IsNullOrWhiteSpace(StoreCode) ? StoreCode : StoreName;
}

public sealed record BranchReportPaymentRow(PaymentMethod Method, decimal Amount, int Count);

public sealed record BranchReportVatRow(decimal RatePercent, decimal BaseAmount, decimal TaxAmount);

public sealed record BranchReportProductRow(string ProductId, string Name, int Quantity, decimal Revenue);

public sealed record BranchReportCashSummary(
    decimal OpeningCash,
    decimal CashSales,
    decimal Change,
    decimal PaidIn,
    decimal PaidOut,
    decimal CashRefunds,
    decimal ExpectedCash)
{
    public static readonly BranchReportCashSummary Empty = new(0m, 0m, 0m, 0m, 0m, 0m, 0m);

    public static BranchReportCashSummary From(CashLedgerSummary summary) => new(
        summary.OpeningCash, summary.CashSales, summary.Change, summary.PaidIn, summary.PaidOut, summary.CashRefunds, summary.ExpectedCash);
}

public sealed record BranchReportSnapshot(
    string ExportId,
    int SchemaVersion,
    BranchReportIdentity Identity,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    DateTimeOffset GeneratedAt,
    decimal GrossRevenue,
    decimal NetRevenue,
    int OrderCount,
    decimal TaxTotal,
    IReadOnlyList<BranchReportPaymentRow> Payments,
    IReadOnlyList<BranchReportVatRow> Vat,
    BranchReportCashSummary Cash,
    IReadOnlyList<BranchReportProductRow> TopProducts)
{
    public const int CurrentSchemaVersion = 1;
    public const int DefaultTopProductCount = 10;

    public static BranchReportSnapshot From(
        DailyRevenueReport report,
        LocalStoreIdentity identity,
        string exportId,
        BranchReportCashSummary cash,
        int topProductCount = DefaultTopProductCount)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(identity);
        if (string.IsNullOrWhiteSpace(exportId)) throw new InvalidOperationException("Thiếu mã export báo cáo chi nhánh.");
        if (topProductCount < 1 || topProductCount > 100) throw new InvalidOperationException("Số lượng top sản phẩm phải từ 1 đến 100.");

        var periodStart = report.Filter.BusinessDate;
        var periodEnd = report.Filter.ThroughDate;
        if (periodEnd < periodStart) throw new InvalidOperationException("Khoảng báo cáo không hợp lệ.");

        return new BranchReportSnapshot(
            exportId.Trim(),
            CurrentSchemaVersion,
            BranchReportIdentity.From(identity).Validate(),
            periodStart,
            periodEnd,
            report.GeneratedAt,
            report.GrossRevenue,
            report.NetRevenue,
            report.OrderCount,
            report.TaxTotal,
            report.PaymentMethods.Select(row => new BranchReportPaymentRow(row.Method, row.Amount, row.PaymentCount)).ToList(),
            BuildVatRows(report),
            cash,
            report.Products
                .OrderByDescending(row => row.Revenue)
                .ThenBy(row => row.ProductId, StringComparer.Ordinal)
                .Take(topProductCount)
                .Select(row => new BranchReportProductRow(row.ProductId, row.Name, row.Quantity, row.Revenue))
                .ToList());
    }

    private static IReadOnlyList<BranchReportVatRow> BuildVatRows(DailyRevenueReport report)
    {
        // The report exposes a single tax total with the configured rate snapshot applied at checkout.
        // Keep the row structure so richer per-rate breakdowns can be added without changing the file format.
        // The taxable base is summed per order (net of discounts, plus taxable service charges, VAT removed when the
        // price already included it). Reports built without it fall back to the previous approximation.
        var baseAmount = report.TaxableBaseTotal ?? report.GrossRevenue - report.TaxTotal;
        var rate = baseAmount > 0m ? Math.Round(report.TaxTotal / baseAmount * 100m, 2, MidpointRounding.AwayFromZero) : 0m;
        return report.TaxTotal == 0m && baseAmount == 0m
            ? []
            : [new BranchReportVatRow(rate, baseAmount, report.TaxTotal)];
    }
}

public sealed record BranchReportPackage(BranchReportSnapshot Snapshot, string ContentHash)
{
    public static BranchReportPackage Create(BranchReportSnapshot snapshot) =>
        new(snapshot, BranchReportSerializer.ComputeHash(snapshot));
}

public sealed record BranchReportValidation(bool IsValid, BranchReportPackage? Package = null, string? Error = null);

/// <summary>
/// Canonical serialization plus SHA-256 content hash so a branch report file is tamper-evident.
/// </summary>
public static class BranchReportSerializer
{
    public const string FileExtension = ".posreport";
    public const int MaximumBytes = 8 * 1024 * 1024;

    public static BranchReportPackage Create(BranchReportSnapshot snapshot) => BranchReportPackage.Create(snapshot);

    public static string Serialize(BranchReportPackage package)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            writer.WriteStartObject();
            writer.WriteString("contentHash", package.ContentHash);
            writer.WritePropertyName("snapshot");
            WriteSnapshot(writer, package.Snapshot);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static BranchReportValidation Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new(false, Error: "File báo cáo chi nhánh trống.");
        if (Encoding.UTF8.GetByteCount(json) > MaximumBytes) return new(false, Error: "File báo cáo chi nhánh vượt giới hạn 8 MB.");
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new(false, Error: "File báo cáo chi nhánh không đúng định dạng.");
            if (!root.TryGetProperty("contentHash", out var hashElement) || hashElement.ValueKind != JsonValueKind.String)
                return new(false, Error: "File báo cáo chi nhánh thiếu checksum.");
            if (!root.TryGetProperty("snapshot", out var snapshotElement) || snapshotElement.ValueKind != JsonValueKind.Object)
                return new(false, Error: "File báo cáo chi nhánh thiếu nội dung.");

            var snapshot = ReadSnapshot(snapshotElement);
            snapshot.Identity.Validate();
            if (snapshot.SchemaVersion != BranchReportSnapshot.CurrentSchemaVersion)
                return new(false, Error: $"Schema báo cáo chi nhánh {snapshot.SchemaVersion} không được hỗ trợ.");
            if (snapshot.PeriodEnd < snapshot.PeriodStart)
                return new(false, Error: "Khoảng báo cáo chi nhánh không hợp lệ.");

            var expected = ComputeHash(snapshot);
            var actual = hashElement.GetString() ?? "";
            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase))
                return new(false, Error: "Checksum báo cáo chi nhánh không khớp; file có thể đã bị sửa.");

            return new(true, new BranchReportPackage(snapshot, expected));
        }
        catch (JsonException) { return new(false, Error: "File báo cáo chi nhánh không đọc được."); }
        catch (InvalidOperationException ex) { return new(false, Error: ex.Message); }
        catch (FormatException) { return new(false, Error: "File báo cáo chi nhánh chứa giá trị không hợp lệ."); }
    }

    public static string ComputeHash(BranchReportSnapshot snapshot)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) WriteSnapshot(writer, snapshot);
        return Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }

    private static void WriteSnapshot(Utf8JsonWriter writer, BranchReportSnapshot snapshot)
    {
        writer.WriteStartObject();
        writer.WriteString("exportId", snapshot.ExportId);
        writer.WriteNumber("schemaVersion", snapshot.SchemaVersion);

        writer.WritePropertyName("identity");
        writer.WriteStartObject();
        writer.WriteString("organizationId", snapshot.Identity.OrganizationId);
        writer.WriteString("organizationName", snapshot.Identity.OrganizationName);
        writer.WriteString("storeId", snapshot.Identity.StoreId);
        writer.WriteString("storeCode", snapshot.Identity.StoreCode);
        writer.WriteString("storeName", snapshot.Identity.StoreName);
        writer.WriteString("deviceId", snapshot.Identity.DeviceId);
        writer.WriteEndObject();

        writer.WriteString("periodStart", snapshot.PeriodStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        writer.WriteString("periodEnd", snapshot.PeriodEnd.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        writer.WriteString("generatedAt", snapshot.GeneratedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        writer.WriteString("grossRevenue", Amount(snapshot.GrossRevenue));
        writer.WriteString("netRevenue", Amount(snapshot.NetRevenue));
        writer.WriteNumber("orderCount", snapshot.OrderCount);
        writer.WriteString("taxTotal", Amount(snapshot.TaxTotal));

        writer.WritePropertyName("payments");
        writer.WriteStartArray();
        foreach (var row in snapshot.Payments.OrderBy(row => row.Method))
        {
            writer.WriteStartObject();
            writer.WriteString("method", row.Method.ToString());
            writer.WriteString("amount", Amount(row.Amount));
            writer.WriteNumber("count", row.Count);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WritePropertyName("vat");
        writer.WriteStartArray();
        foreach (var row in snapshot.Vat.OrderBy(row => row.RatePercent))
        {
            writer.WriteStartObject();
            writer.WriteString("rate", Amount(row.RatePercent));
            writer.WriteString("baseAmount", Amount(row.BaseAmount));
            writer.WriteString("taxAmount", Amount(row.TaxAmount));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WritePropertyName("cash");
        writer.WriteStartObject();
        writer.WriteString("openingCash", Amount(snapshot.Cash.OpeningCash));
        writer.WriteString("cashSales", Amount(snapshot.Cash.CashSales));
        writer.WriteString("change", Amount(snapshot.Cash.Change));
        writer.WriteString("paidIn", Amount(snapshot.Cash.PaidIn));
        writer.WriteString("paidOut", Amount(snapshot.Cash.PaidOut));
        writer.WriteString("cashRefunds", Amount(snapshot.Cash.CashRefunds));
        writer.WriteString("expectedCash", Amount(snapshot.Cash.ExpectedCash));
        writer.WriteEndObject();

        writer.WritePropertyName("topProducts");
        writer.WriteStartArray();
        foreach (var row in snapshot.TopProducts.OrderByDescending(row => row.Revenue).ThenBy(row => row.ProductId, StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("productId", row.ProductId);
            writer.WriteString("name", row.Name);
            writer.WriteNumber("quantity", row.Quantity);
            writer.WriteString("revenue", Amount(row.Revenue));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteEndObject();
    }

    private static BranchReportSnapshot ReadSnapshot(JsonElement element)
    {
        var identityElement = element.GetProperty("identity");
        var identity = new BranchReportIdentity(
            ReadString(identityElement, "organizationId"),
            ReadString(identityElement, "organizationName"),
            ReadString(identityElement, "storeId"),
            ReadString(identityElement, "storeCode"),
            ReadString(identityElement, "storeName"),
            ReadString(identityElement, "deviceId"));

        var payments = new List<BranchReportPaymentRow>();
        foreach (var row in element.GetProperty("payments").EnumerateArray())
        {
            if (!Enum.TryParse<PaymentMethod>(ReadString(row, "method"), out var method))
                throw new FormatException("Phương thức thanh toán không hợp lệ.");
            payments.Add(new BranchReportPaymentRow(method, ReadAmount(row, "amount"), row.GetProperty("count").GetInt32()));
        }

        var vat = new List<BranchReportVatRow>();
        foreach (var row in element.GetProperty("vat").EnumerateArray())
            vat.Add(new BranchReportVatRow(ReadAmount(row, "rate"), ReadAmount(row, "baseAmount"), ReadAmount(row, "taxAmount")));

        var cashElement = element.GetProperty("cash");
        var cash = new BranchReportCashSummary(
            ReadAmount(cashElement, "openingCash"),
            ReadAmount(cashElement, "cashSales"),
            ReadAmount(cashElement, "change"),
            ReadAmount(cashElement, "paidIn"),
            ReadAmount(cashElement, "paidOut"),
            ReadAmount(cashElement, "cashRefunds"),
            ReadAmount(cashElement, "expectedCash"));

        var products = new List<BranchReportProductRow>();
        foreach (var row in element.GetProperty("topProducts").EnumerateArray())
            products.Add(new BranchReportProductRow(ReadString(row, "productId"), ReadString(row, "name"), row.GetProperty("quantity").GetInt32(), ReadAmount(row, "revenue")));

        return new BranchReportSnapshot(
            ReadString(element, "exportId"),
            element.GetProperty("schemaVersion").GetInt32(),
            identity,
            DateOnly.ParseExact(ReadString(element, "periodStart"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateOnly.ParseExact(ReadString(element, "periodEnd"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset.Parse(ReadString(element, "generatedAt"), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            ReadAmount(element, "grossRevenue"),
            ReadAmount(element, "netRevenue"),
            element.GetProperty("orderCount").GetInt32(),
            ReadAmount(element, "taxTotal"),
            payments,
            vat,
            cash,
            products);
    }

    private static string ReadString(JsonElement element, string name)
    {
        var value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String) throw new FormatException($"Trường {name} không hợp lệ.");
        return value.GetString() ?? "";
    }

    private static decimal ReadAmount(JsonElement element, string name)
    {
        var raw = ReadString(element, name);
        return decimal.Parse(raw, NumberStyles.Number, CultureInfo.InvariantCulture);
    }

    private static string Amount(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}

public interface IBranchReportService
{
    /// <summary>Exports one branch report file for the period and returns its path.</summary>
    Task<string> ExportAsync(DateOnly from, DateOnly through, string? destinationDirectory = null, CancellationToken cancellationToken = default);

    /// <summary>Validates and aggregates branch report files for head-office review.</summary>
    Task<BranchReportAggregate> ImportAsync(IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default);
}

/// <summary>
/// Export requires report access; importing branch files for head-office aggregation requires the data-import permission.
/// </summary>
public sealed class AuthorizedBranchReportService(IBranchReportService inner, AuthSession auth) : IBranchReportService
{
    public Task<string> ExportAsync(DateOnly from, DateOnly through, string? destinationDirectory = null, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.ReportsOrders);
        return inner.ExportAsync(from, through, destinationDirectory, cancellationToken);
    }

    public Task<BranchReportAggregate> ImportAsync(IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default)
    {
        Require(PosPermission.DataImportManage);
        return inner.ImportAsync(filePaths, cancellationToken);
    }

    private void Require(PosPermission permission)
    {
        if (!auth.HasPermission(permission)) throw new UnauthorizedAccessException();
    }
}

public sealed record BranchReportStoreTotal(
    string StoreKey,
    string StoreName,
    string OrganizationName,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal GrossRevenue,
    decimal NetRevenue,
    int OrderCount,
    decimal TaxTotal,
    decimal ExpectedCash);

public sealed record BranchReportAggregate(
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    IReadOnlyList<BranchReportStoreTotal> Stores,
    decimal GrossRevenue,
    decimal NetRevenue,
    int OrderCount,
    decimal TaxTotal,
    decimal ExpectedCash,
    IReadOnlyList<BranchReportPaymentRow> Payments,
    IReadOnlyList<BranchReportProductRow> TopProducts,
    IReadOnlyList<string> DuplicateExportIds,
    IReadOnlyList<string> RejectedFiles)
{
    public static BranchReportAggregate Empty(DateOnly periodStart, DateOnly periodEnd) =>
        new(periodStart, periodEnd, [], 0m, 0m, 0, 0m, 0m, [], [], [], []);
}

/// <summary>
/// Aggregates validated branch report packages for head-office review. Duplicate export IDs and same-store/same-period
/// re-exports are ignored; overlapping periods for one store and cross-organization files are rejected.
/// </summary>
public static class BranchReportAggregator
{
    public static BranchReportAggregate Aggregate(IEnumerable<BranchReportValidation> validations)
    {
        ArgumentNullException.ThrowIfNull(validations);

        var accepted = new List<BranchReportSnapshot>();
        var duplicates = new List<string>();
        var rejected = new List<string>();
        var seenExportIds = new HashSet<string>(StringComparer.Ordinal);
        string? organizationKey = null;

        foreach (var validation in validations)
        {
            if (validation is not { IsValid: true, Package: not null })
            {
                rejected.Add(validation.Error ?? "File báo cáo chi nhánh không hợp lệ.");
                continue;
            }

            var snapshot = validation.Package.Snapshot;
            if (!seenExportIds.Add(snapshot.ExportId))
            {
                duplicates.Add(snapshot.ExportId);
                continue;
            }

            var currentOrganizationKey = OrganizationKey(snapshot.Identity);
            if (organizationKey is not null && !string.Equals(organizationKey, currentOrganizationKey, StringComparison.OrdinalIgnoreCase))
            {
                rejected.Add($"Báo cáo {snapshot.ExportId} thuộc tổ chức khác; không được cộng chung.");
                continue;
            }

            var sameStore = accepted.Where(existing =>
                string.Equals(existing.Identity.StoreKey, snapshot.Identity.StoreKey, StringComparison.OrdinalIgnoreCase)).ToList();
            if (sameStore.Any(existing => existing.PeriodStart == snapshot.PeriodStart && existing.PeriodEnd == snapshot.PeriodEnd))
            {
                duplicates.Add(snapshot.ExportId);
                continue;
            }
            if (sameStore.Any(existing => existing.PeriodStart <= snapshot.PeriodEnd && snapshot.PeriodStart <= existing.PeriodEnd))
            {
                rejected.Add($"Báo cáo {snapshot.ExportId} có kỳ chồng lấn cho chi nhánh {snapshot.Identity.StoreKey}.");
                continue;
            }

            organizationKey ??= currentOrganizationKey;
            accepted.Add(snapshot);
        }

        if (accepted.Count == 0) return BranchReportAggregate.Empty(DateOnly.MinValue, DateOnly.MinValue) with
        {
            DuplicateExportIds = duplicates,
            RejectedFiles = rejected
        };

        var periodStart = accepted.Min(snapshot => snapshot.PeriodStart);
        var periodEnd = accepted.Max(snapshot => snapshot.PeriodEnd);
        var stores = accepted
            .GroupBy(snapshot => snapshot.Identity.StoreKey, StringComparer.Ordinal)
            .Select(group =>
            {
                var latest = group.OrderByDescending(snapshot => snapshot.GeneratedAt).First();
                return new BranchReportStoreTotal(
                    group.Key,
                    latest.Identity.StoreName,
                    latest.Identity.OrganizationName,
                    group.Min(snapshot => snapshot.PeriodStart),
                    group.Max(snapshot => snapshot.PeriodEnd),
                    group.Sum(snapshot => snapshot.GrossRevenue),
                    group.Sum(snapshot => snapshot.NetRevenue),
                    group.Sum(snapshot => snapshot.OrderCount),
                    group.Sum(snapshot => snapshot.TaxTotal),
                    group.Sum(snapshot => snapshot.Cash.ExpectedCash));
            })
            .OrderBy(total => total.StoreName, StringComparer.Ordinal)
            .ThenBy(total => total.StoreKey, StringComparer.Ordinal)
            .ToList();

        var payments = accepted
            .SelectMany(snapshot => snapshot.Payments)
            .GroupBy(row => row.Method)
            .Select(group => new BranchReportPaymentRow(group.Key, group.Sum(row => row.Amount), group.Sum(row => row.Count)))
            .OrderBy(row => row.Method)
            .ToList();

        var topProducts = accepted
            .SelectMany(snapshot => snapshot.TopProducts)
            .GroupBy(row => row.ProductId, StringComparer.Ordinal)
            .Select(group => new BranchReportProductRow(
                group.Key,
                group.OrderByDescending(row => row.Revenue).First().Name,
                group.Sum(row => row.Quantity),
                group.Sum(row => row.Revenue)))
            .OrderByDescending(row => row.Revenue)
            .ThenBy(row => row.ProductId, StringComparer.Ordinal)
            .Take(BranchReportSnapshot.DefaultTopProductCount)
            .ToList();

        return new BranchReportAggregate(
            periodStart,
            periodEnd,
            stores,
            accepted.Sum(snapshot => snapshot.GrossRevenue),
            accepted.Sum(snapshot => snapshot.NetRevenue),
            accepted.Sum(snapshot => snapshot.OrderCount),
            accepted.Sum(snapshot => snapshot.TaxTotal),
            accepted.Sum(snapshot => snapshot.Cash.ExpectedCash),
            payments,
            topProducts,
            duplicates,
            rejected);
    }

    private static string OrganizationKey(BranchReportIdentity identity) =>
        !string.IsNullOrWhiteSpace(identity.OrganizationId)
            ? identity.OrganizationId.Trim()
            : identity.OrganizationName.Trim();
}
