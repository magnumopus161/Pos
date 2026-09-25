using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class BranchReportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-branch-report-" + Guid.NewGuid().ToString("N"));
    private readonly string _dbPath;

    public BranchReportTests()
    {
        Directory.CreateDirectory(_root);
        _dbPath = Path.Combine(_root, "pos.db3");
    }

    [Fact]
    public void Branch_report_round_trips_and_detects_tampering()
    {
        var snapshot = Snapshot("store-q1", "Chi nhánh Quận 1", gross: 12_000_000m, orders: 120);
        var package = BranchReportSerializer.Create(snapshot);
        var json = BranchReportSerializer.Serialize(package);

        var valid = BranchReportSerializer.Parse(json);
        Assert.True(valid.IsValid, valid.Error);
        Assert.Equal(snapshot.ExportId, valid.Package!.Snapshot.ExportId);
        Assert.Equal("store-q1", valid.Package.Snapshot.Identity.StoreKey);
        Assert.Equal(12_000_000m, valid.Package.Snapshot.GrossRevenue);
        Assert.Equal(2, valid.Package.Snapshot.Payments.Count);

        var tampered = json.Replace("\"grossRevenue\":\"12000000\"", "\"grossRevenue\":\"99000000\"", StringComparison.Ordinal);
        Assert.NotEqual(json, tampered);
        var invalid = BranchReportSerializer.Parse(tampered);
        Assert.False(invalid.IsValid);
        Assert.Contains("Checksum", invalid.Error);

        Assert.False(BranchReportSerializer.Parse("{ not json").IsValid);
        Assert.False(BranchReportSerializer.Parse("{}").IsValid);
    }

    [Fact]
    public void Branch_report_aggregates_multiple_stores_and_ignores_duplicate_exports()
    {
        var q1 = BranchReportPackage.Create(Snapshot("store-q1", "Chi nhánh Quận 1", gross: 12_000_000m, orders: 120));
        var q3 = BranchReportPackage.Create(Snapshot("store-q3", "Chi nhánh Quận 3", gross: 8_000_000m, orders: 80));
        var duplicateQ1 = BranchReportPackage.Create(q1.Snapshot);

        var aggregate = BranchReportAggregator.Aggregate(
        [
            new(true, q1),
            new(true, q3),
            new(true, duplicateQ1),
            new(false, Error: "file lỗi")
        ]);

        Assert.Equal(2, aggregate.Stores.Count);
        Assert.Equal(20_000_000m, aggregate.GrossRevenue);
        Assert.Equal(200, aggregate.OrderCount);
        Assert.Equal(1_600_000m, aggregate.TaxTotal);
        Assert.Contains(q1.Snapshot.ExportId, aggregate.DuplicateExportIds);
        Assert.Single(aggregate.RejectedFiles);
        Assert.Equal(6_000_000m, aggregate.Payments.Single(row => row.Method == PaymentMethod.Cash).Amount);
        Assert.Equal("Cà phê sữa", aggregate.TopProducts.First().Name);
        Assert.Equal("Chi nhánh Quận 1", aggregate.Stores.First().StoreName);
    }

    [Fact]
    public void Branch_report_rejects_cross_organization_and_overlapping_store_periods()
    {
        var q1 = Snapshot("store-q1", "Chi nhánh Quận 1", gross: 12_000_000m, orders: 120);
        var q1Reexport = q1 with { ExportId = Guid.NewGuid().ToString("N"), GeneratedAt = q1.GeneratedAt.AddMinutes(5) };
        var q1Overlap = q1 with
        {
            ExportId = Guid.NewGuid().ToString("N"),
            PeriodStart = q1.PeriodEnd,
            PeriodEnd = q1.PeriodEnd.AddDays(3)
        };
        var q3 = Snapshot("store-q3", "Chi nhánh Quận 3", gross: 8_000_000m, orders: 80);
        var foreign = Snapshot("store-foreign", "Chi nhánh ngoài tổ chức", gross: 99_000_000m, orders: 1) with
        {
            Identity = new BranchReportIdentity("org-foreign", "Chuỗi khác", "store-foreign", "FOREIGN", "Chi nhánh ngoài tổ chức", "device-x")
        };

        var aggregate = BranchReportAggregator.Aggregate(
        [
            new(true, BranchReportPackage.Create(q1)),
            new(true, BranchReportPackage.Create(q1Reexport)),
            new(true, BranchReportPackage.Create(q1Overlap)),
            new(true, BranchReportPackage.Create(q3)),
            new(true, BranchReportPackage.Create(foreign))
        ]);

        Assert.Equal(2, aggregate.Stores.Count);
        Assert.Equal(20_000_000m, aggregate.GrossRevenue);
        Assert.Contains(q1Reexport.ExportId, aggregate.DuplicateExportIds);
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("chồng lấn", StringComparison.Ordinal));
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("tổ chức khác", StringComparison.Ordinal));
    }

    [Fact]
    public void Branch_report_requires_organization_identity()
    {
        var snapshot = Snapshot("store-q1", "Chi nhánh Quận 1", gross: 1_000_000m, orders: 10) with
        {
            Identity = new BranchReportIdentity("", "", "store-q1", "Q1", "Chi nhánh Quận 1", "device-1")
        };

        var validation = BranchReportSerializer.Parse(BranchReportSerializer.Serialize(BranchReportSerializer.Create(snapshot)));
        Assert.False(validation.IsValid);
        Assert.Contains("tổ chức", validation.Error);
    }

    [Fact]
    public async Task Branch_report_service_exports_file_with_identity_hash_and_cash_summary()
    {
        var settings = new SqliteSettingsStore(_dbPath);
        await settings.SetLocalStoreIdentityAsync(new LocalStoreIdentity(
            OrganizationId: "org-local", OrganizationName: "Chuỗi Cafe Nhỏ",
            StoreId: "store-q1", StoreCode: "Q1", StoreName: "Chi nhánh Quận 1",
            DeviceId: "device-1", DeviceName: "Máy thu ngân 1"));

        var cashLedger = new FakeCashLedgerStore(
            new CashMovement("m1", CashMovementType.OpeningCash, 1_000_000m, "opening", "", "admin", "Quản trị", "s1", DateTimeOffset.UtcNow),
            new CashMovement("m2", CashMovementType.CashSale, 500_000m, "sale", "", "admin", "Quản trị", "s1", DateTimeOffset.UtcNow),
            new CashMovement("m3", CashMovementType.PaidOut, 200_000m, "purchase", "", "admin", "Quản trị", "s1", DateTimeOffset.UtcNow));

        var service = new BranchReportService(
            new FakeRevenueReportService(SnapshotReport(gross: 12_000_000m, orders: 120)),
            settings,
            cashLedger,
            () => DateTimeOffset.Parse("2026-09-11T10:00:00Z"),
            _root);

        var path = await service.ExportAsync(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 11));

        Assert.True(File.Exists(path));
        Assert.EndsWith(BranchReportSerializer.FileExtension, path);
        Assert.Contains("store-q1", Path.GetFileName(path));

        var validation = BranchReportSerializer.Parse(await File.ReadAllTextAsync(path));
        Assert.True(validation.IsValid, validation.Error);
        var snapshot = validation.Package!.Snapshot;
        Assert.Equal("Chuỗi Cafe Nhỏ", snapshot.Identity.OrganizationName);
        Assert.Equal("store-q1", snapshot.Identity.StoreKey);
        Assert.Equal(new DateOnly(2026, 9, 1), snapshot.PeriodStart);
        Assert.Equal(new DateOnly(2026, 9, 11), snapshot.PeriodEnd);
        Assert.Equal(1_000_000m, snapshot.Cash.OpeningCash);
        Assert.Equal(500_000m, snapshot.Cash.CashSales);
        Assert.Equal(200_000m, snapshot.Cash.PaidOut);
        Assert.Equal(1_300_000m, snapshot.Cash.ExpectedCash);
        Assert.Empty(Directory.GetFiles(_root, "*.partial-*"));
    }

    [Fact]
    public async Task Branch_report_import_reads_files_and_reports_missing_ones()
    {
        var settings = new SqliteSettingsStore(_dbPath);
        await settings.SetLocalStoreIdentityAsync(new LocalStoreIdentity(
            OrganizationId: "org-local", OrganizationName: "Chuỗi Cafe Nhỏ",
            StoreId: "store-q1", StoreCode: "Q1", StoreName: "Chi nhánh Quận 1", DeviceId: "device-1"));
        var service = new BranchReportService(new FakeRevenueReportService(SnapshotReport(1_000_000m, 10)), settings, defaultDirectory: _root);
        var first = await service.ExportAsync(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 11));

        var aggregate = await service.ImportAsync([first, Path.Combine(_root, "missing.posreport"), first]);

        Assert.Single(aggregate.Stores);
        Assert.Equal(1_000_000m, aggregate.GrossRevenue);
        Assert.Single(aggregate.DuplicateExportIds);
        Assert.Single(aggregate.RejectedFiles);
    }

    [Fact]
    public async Task Branch_report_rejects_reversed_period_and_keeps_valid_file_when_invalid_files_are_selected()
    {
        var settings = new SqliteSettingsStore(_dbPath);
        await settings.SetLocalStoreIdentityAsync(new LocalStoreIdentity(
            OrganizationId: "org-local", OrganizationName: "Chuỗi Cafe Nhỏ",
            StoreId: "store-q1", StoreCode: "Q1", StoreName: "Chi nhánh Quận 1", DeviceId: "device-1"));
        var service = new BranchReportService(new FakeRevenueReportService(SnapshotReport(1_000_000m, 10)), settings, defaultDirectory: _root);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExportAsync(new DateOnly(2026, 9, 12), new DateOnly(2026, 9, 11)));
        Assert.Empty(Directory.GetFiles(_root, "*.posreport"));
        var valid = await service.ExportAsync(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 11));
        var invalidJson = Path.Combine(_root, "invalid.posreport");
        var missingSchema = Path.Combine(_root, "missing-schema.posreport");
        var empty = Path.Combine(_root, "empty.posreport");
        var oversized = Path.Combine(_root, "oversized.posreport");
        await File.WriteAllTextAsync(invalidJson, "{ invalid json");
        await File.WriteAllTextAsync(missingSchema, "{}");
        await File.WriteAllTextAsync(empty, "");
        await File.WriteAllBytesAsync(oversized, new byte[BranchReportSerializer.MaximumBytes + 1]);

        var aggregate = await service.ImportAsync([valid, invalidJson, missingSchema, empty, oversized,
            Path.Combine(_root, "missing.posreport")]);
        Assert.Single(aggregate.Stores);
        Assert.Equal(1_000_000m, aggregate.GrossRevenue);
        Assert.Equal(10, aggregate.OrderCount);
        Assert.Equal(5, aggregate.RejectedFiles.Count);
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("không đọc được", StringComparison.Ordinal));
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("thiếu checksum", StringComparison.Ordinal));
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("trống", StringComparison.Ordinal));
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("8 MB", StringComparison.Ordinal));
        Assert.Contains(aggregate.RejectedFiles, error => error.Contains("Không tìm thấy", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Branch_report_export_and_import_require_permissions()
    {
        var auth = new AuthSession(new FakeUserStore(), new FakeSessionStore(), new FakeHasher());
        var inner = new RecordingBranchReportService();
        var authorized = new AuthorizedBranchReportService(inner, auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => authorized.ExportAsync(new DateOnly(2026, 9, 1), new DateOnly(2026, 9, 11)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => authorized.ImportAsync([]));
        Assert.Equal(0, inner.ExportCalls + inner.ImportCalls);
    }

    private static BranchReportSnapshot Snapshot(string storeId, string storeName, decimal gross, int orders) => new(
        Guid.NewGuid().ToString("N"),
        BranchReportSnapshot.CurrentSchemaVersion,
        new BranchReportIdentity("org-local", "Chuỗi Cafe Nhỏ", storeId, storeId.ToUpperInvariant(), storeName, "device-1"),
        new DateOnly(2026, 9, 1),
        new DateOnly(2026, 9, 11),
        DateTimeOffset.Parse("2026-09-11T10:00:00Z"),
        gross,
        gross,
        orders,
        gross * 0.08m,
        [
            new BranchReportPaymentRow(PaymentMethod.Cash, gross * 0.3m, orders / 3),
            new BranchReportPaymentRow(PaymentMethod.QrTransfer, gross * 0.7m, orders - orders / 3)
        ],
        [new BranchReportVatRow(8m, gross - gross * 0.08m, gross * 0.08m)],
        new BranchReportCashSummary(1_000_000m, gross * 0.3m, 0m, 0m, 0m, 0m, 1_000_000m + gross * 0.3m),
        [
            new BranchReportProductRow("coffee", "Cà phê sữa", 40, gross * 0.6m),
            new BranchReportProductRow("tea", "Trà đào", 30, gross * 0.4m)
        ]);

    private static DailyRevenueReport SnapshotReport(decimal gross, int orders) => new(
        new DailyRevenueFilter(new DateOnly(2026, 9, 1), EndDate: new DateOnly(2026, 9, 11)),
        DateTimeOffset.Parse("2026-09-11T10:00:00Z"),
        gross,
        gross,
        orders,
        orders == 0 ? 0m : gross / orders,
        gross * 0.08m,
        [new ProductSalesRow("coffee", "Cà phê sữa", 40, gross * 0.6m, 30, 60m, 1)],
        [],
        [],
        [new PaymentMethodRow(PaymentMethod.Cash, gross * 0.3m, orders / 3, 30m, false)],
        []);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private sealed class FakeRevenueReportService(DailyRevenueReport report) : IDailyRevenueReportService
    {
        public Task<DailyRevenueReport> GenerateAsync(DailyRevenueFilter filter) => Task.FromResult(report);
    }

    private sealed class FakeCashLedgerStore(params CashMovement[] movements) : ICashLedgerStore
    {
        public Task<CashMovement> AddAsync(CashMovement movement, CancellationToken cancellationToken = default) => Task.FromResult(movement);
        public Task<IReadOnlyList<CashMovement>> BySessionAsync(string workSessionId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CashMovement>>(movements.Where(movement => movement.WorkSessionId == workSessionId).ToList());
        public Task<IReadOnlyList<CashMovement>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CashMovementType? type = null, string? workSessionId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CashMovement>>(movements
                .Where(movement => type is null || movement.Type == type)
                .Where(movement => workSessionId is null || movement.WorkSessionId == workSessionId)
                .ToList());
        public Task<CashMovement?> FindAsync(string id, CancellationToken cancellationToken = default) =>
            Task.FromResult(movements.FirstOrDefault(movement => movement.Id == id));
    }

    private sealed class RecordingBranchReportService : IBranchReportService
    {
        public int ExportCalls { get; private set; }
        public int ImportCalls { get; private set; }
        public Task<string> ExportAsync(DateOnly from, DateOnly through, string? destinationDirectory = null, CancellationToken cancellationToken = default)
        {
            ExportCalls++;
            return Task.FromResult("never");
        }
        public Task<BranchReportAggregate> ImportAsync(IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default)
        {
            ImportCalls++;
            return Task.FromResult(BranchReportAggregate.Empty(DateOnly.MinValue, DateOnly.MinValue));
        }
    }

    private sealed class FakeUserStore : IUserStore
    {
        public Task<int> CountAsync() => Task.FromResult(0);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>([]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult<UserAccount?>(null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
        public Task SaveAsync(UserAccount user) => Task.CompletedTask;
    }

    private sealed class FakeSessionStore : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
        public Task<WorkSession?> FindAsync(string id) => Task.FromResult<WorkSession?>(null);
    }

    private sealed class FakeHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string encodedHash) => password == encodedHash;
        public bool NeedsRehash(string encodedHash) => false;
    }
}
