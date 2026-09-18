using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class CommercialSafetyTests
{
    [Fact]
    public async Task Backup_restore_roundtrip_is_verified_and_old_order_schema_migrates()
    {
        var root = TempDirectory();
        try
        {
            var dbPath = Path.Combine(root, "pos.db3");
            var auth = await AuthContext.CreateAsync();
            var original = PaidOrder("ORD-BACKUP", auth.Session, quantity: 1);
            using (var db = new SQLiteConnection(dbPath))
            {
                db.CreateTable<OldOrderRow>();
                db.Insert(OldOrderRow.From(original));
            }
            Directory.CreateDirectory(Path.Combine(root, "user-assets"));
            await File.WriteAllTextAsync(Path.Combine(root, "user-assets", "logo.txt"), "original-logo");
            var identity = new LocalStoreIdentity(
                OrganizationId: "org-chain", OrganizationName: "Chuỗi nhỏ", StoreId: "store-q1",
                StoreCode: "Q1", StoreName: "Chi nhánh Quận 1", DeviceId: "device-1", DeviceName: "Máy thu ngân", LicenseId: "lic-1");
            using (var db = new SQLiteConnection(dbPath))
            {
                db.Execute("CREATE TABLE IF NOT EXISTS settings (Key TEXT PRIMARY KEY, DecimalValue NUMERIC NOT NULL DEFAULT 0, TextValue TEXT NOT NULL DEFAULT '', StringValue TEXT NOT NULL DEFAULT '')");
                db.Execute("INSERT OR REPLACE INTO settings (Key, StringValue) VALUES (?, ?)", "local-store-identity", System.Text.Json.JsonSerializer.Serialize(identity));
            }

            var protection = new LocalDataProtectionService(root, dbPath, auth.Auth);
            var backup = await protection.CreateBackupAsync(Path.Combine(root, "external-backups"));
            Assert.DoesNotMatch("\\.partial$", backup);
            await using (var package = File.OpenRead(backup))
            {
                var validation = await protection.ValidateAsync(package);
                Assert.Equal("store-q1", validation.Manifest?.StoreIdentity?.StoreId);
                Assert.Equal("Chi nhánh Quận 1", validation.Manifest?.StoreIdentity?.StoreName);
            }
            await File.WriteAllTextAsync(Path.Combine(root, "user-assets", "logo.txt"), "changed-logo");
            using (var db = new SQLiteConnection(dbPath)) db.Execute("DELETE FROM orders");

            await using (var stream = File.OpenRead(backup))
                await protection.QueueRestoreAsync(stream, "KHÔI PHỤC");
            Assert.True((await protection.GetStatusAsync()).RestorePending);
            LocalDataProtectionService.ApplyPendingRestore(root, dbPath);

            var restored = await new SqliteOrderStore(dbPath).ByDateAsync(DateOnly.FromDateTime(original.PlacedAt.LocalDateTime));
            Assert.Single(restored);
            Assert.Equal("ORD-BACKUP", restored[0].Code);
            Assert.Null(restored[0].DiningTableSnapshot);
            Assert.Equal("original-logo", await File.ReadAllTextAsync(Path.Combine(root, "user-assets", "logo.txt")));
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(root, "backups", "safety"), "*.bbbackup"));
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public async Task Scheduled_backup_runs_when_due_and_business_export_is_portable()
    {
        var root = TempDirectory();
        try
        {
            var dbPath = Path.Combine(root, "pos.db3");
            using (var db = new SQLiteConnection(dbPath)) { db.CreateTable<ProofRow>(); db.Insert(new ProofRow { Id = 1, Value = "scheduled" }); }
            var auth = await AuthContext.CreateAsync();
            var service = new LocalDataProtectionService(root, dbPath, auth.Auth);
            var destination = Path.Combine(root, "scheduled");
            await service.SetScheduleAsync(new(true, 1, destination));
            await service.RunScheduledBackupIfDueAsync();
            Assert.Single(Directory.GetFiles(destination, "*.bbbackup"));
            Assert.NotNull((await service.GetStatusAsync()).LastSuccessfulAt);
            await service.RunScheduledBackupIfDueAsync();
            Assert.Single(Directory.GetFiles(destination, "*.bbbackup"));
            var closeShiftBackup = await service.CreateCloseShiftBackupIfConfiguredAsync();
            Assert.NotNull(closeShiftBackup);
            Assert.Equal(2, Directory.GetFiles(destination, "*.bbbackup").Length);
            var export = await service.ExportBusinessDataAsync(Path.Combine(root, "exports"));
            using var archive = System.IO.Compression.ZipFile.OpenRead(export);
            Assert.Contains(archive.Entries, x => x.FullName == "orders.csv");
            Assert.Contains(archive.Entries, x => x.FullName == "cash-ledger.csv");
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public void Backup_health_warns_when_disabled_failed_or_stale()
    {
        var now = new DateTimeOffset(2026, 9, 11, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(BackupHealthState.AutomaticBackupOff,
            BackupHealthPolicy.Evaluate(new(new(false, 24, "backups")), now).State);
        Assert.Equal(BackupHealthState.NeverSucceeded,
            BackupHealthPolicy.Evaluate(new(new(true, 24, "backups")), now).State);
        Assert.Equal(BackupHealthState.Stale,
            BackupHealthPolicy.Evaluate(new(new(true, 24, "backups"), now.AddHours(-49)), now).State);
        Assert.Equal(BackupHealthState.Failed,
            BackupHealthPolicy.Evaluate(new(new(true, 24, "backups"), now.AddHours(-1), LastError: "Disk full", LastAttemptAt: now), now).State);
        Assert.Equal(BackupHealthState.Healthy,
            BackupHealthPolicy.Evaluate(new(new(true, 24, "backups"), now.AddHours(-23)), now).State);
    }

    [Fact]
    public async Task Close_shift_backup_is_skipped_when_schedule_is_not_configured()
    {
        var root = TempDirectory();
        try
        {
            var dbPath = Path.Combine(root, "pos.db3");
            using (var db = new SQLiteConnection(dbPath)) db.CreateTable<ProofRow>();
            var auth = await AuthContext.CreateAsync();
            var service = new LocalDataProtectionService(root, dbPath, auth.Auth);

            Assert.Null(await service.CreateCloseShiftBackupIfConfiguredAsync());
            Assert.Empty(Directory.Exists(Path.Combine(root, "backups"))
                ? Directory.GetFiles(Path.Combine(root, "backups"), "*.bbbackup")
                : []);
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public async Task Corrupt_backup_is_rejected_without_touching_live_database()
    {
        var root = TempDirectory();
        try
        {
            var dbPath = Path.Combine(root, "pos.db3");
            using (var db = new SQLiteConnection(dbPath)) { db.CreateTable<ProofRow>(); db.Insert(new ProofRow { Id = 1, Value = "live" }); }
            var auth = await AuthContext.CreateAsync();
            var service = new LocalDataProtectionService(root, dbPath, auth.Auth);
            await using var corrupt = new MemoryStream("not a backup"u8.ToArray());
            var validation = await service.ValidateAsync(corrupt);
            Assert.False(validation.IsValid);
            await using var corruptRestore = new MemoryStream("not a backup"u8.ToArray());
            await Assert.ThrowsAsync<InvalidDataException>(() => service.QueueRestoreAsync(corruptRestore, "KHÔI PHỤC"));
            using var verify = new SQLiteConnection(dbPath);
            Assert.Equal("live", verify.Find<ProofRow>(1).Value);
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public async Task Restore_is_blocked_while_payment_is_unresolved_and_can_retry_after_resolution()
    {
        var root = TempDirectory();
        try
        {
            var dbPath = Path.Combine(root, "pos.db3");
            using (var db = new SQLiteConnection(dbPath)) { db.CreateTable<ProofRow>(); db.Insert(new ProofRow { Id = 1, Value = "safe" }); }
            var auth = await AuthContext.CreateAsync();
            var service = new LocalDataProtectionService(root, dbPath, auth.Auth);
            var backup = await service.CreateBackupAsync(Path.Combine(root, "external-backups"));
            var session = PaymentSession.Create("ORD-PENDING-RESTORE", 50_000m, "cashier", "Thu ngân", "shift");
            using (var db = new SQLiteConnection(dbPath))
            {
                db.Execute("CREATE TABLE payment_sessions (Id TEXT PRIMARY KEY, OrderCode TEXT, Status INTEGER, SessionJson TEXT, UpdatedAt TEXT)");
                db.Execute("INSERT INTO payment_sessions (Id, OrderCode, Status, SessionJson, UpdatedAt) VALUES (?, ?, ?, ?, ?)",
                    session.Id, session.OrderCode, (int)session.Status, System.Text.Json.JsonSerializer.Serialize(session), DateTimeOffset.Now.ToString("O"));
            }

            await using (var stream = File.OpenRead(backup))
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.QueueRestoreAsync(stream, "KHÔI PHỤC"));
                Assert.Contains("phiên thanh toán đang chờ", error.Message);
            }
            Assert.False((await service.GetStatusAsync()).RestorePending);

            var paid = session with { Status = PaymentSessionStatus.Paid };
            using (var db = new SQLiteConnection(dbPath))
                db.Execute("UPDATE payment_sessions SET Status = ?, SessionJson = ? WHERE Id = ?", (int)paid.Status, System.Text.Json.JsonSerializer.Serialize(paid), paid.Id);
            await using (var retry = File.OpenRead(backup)) await service.QueueRestoreAsync(retry, "KHÔI PHỤC");
            Assert.True((await service.GetStatusAsync()).RestorePending);
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public async Task Partial_refund_is_idempotent_bounded_and_updates_cash_and_reports()
    {
        var root = TempDirectory();
        try
        {
            var dbPath = Path.Combine(root, "pos.db3");
            var ctx = await AuthContext.CreateAsync();
            var order = PaidOrder("ORD-REFUND", ctx.Session, quantity: 2) with { CustomerSnapshot = new("customer-1", "Khách E2E", "***1234", "Thành viên") };
            var orders = new SqliteOrderStore(dbPath);
            await orders.SaveAsync(order);
            using (var db = new SQLiteConnection(dbPath))
            {
                db.CreateTable<TestInventoryMovementRow>();
                db.Insert(new TestInventoryMovementRow { Id = "sale-stock", IngredientId = "beans", Type = (int)InventoryMovementType.Sale, QuantityDelta = -2m, ReferenceId = order.Code, ActorId = ctx.Auth.User!.Id, WorkSessionId = ctx.Session.Id, IdempotencyKey = $"stock-sale:{order.Code}:line:0:recipe", CreatedAt = DateTimeOffset.Now.ToString("O") });
                db.CreateTable<TestLoyaltyRow>();
                db.Insert(new TestLoyaltyRow { Id = "earn", CustomerId = "customer-1", OrderId = order.Code, Type = (int)LoyaltyLedgerEntryType.Earn, Points = 10, MonetaryValue = order.Total, IdempotencyKey = "earn-order", ActorId = ctx.Auth.User.Id, WorkSessionId = ctx.Session.Id, CreatedAt = DateTimeOffset.Now.ToString("O") });
                db.Insert(new TestLoyaltyRow { Id = "redeem-reserve", CustomerId = "customer-1", OrderId = order.Code, Type = (int)LoyaltyLedgerEntryType.Reserve, Points = -10, MonetaryValue = 10_000m, IdempotencyKey = "redeem-order", ActorId = ctx.Auth.User.Id, WorkSessionId = ctx.Session.Id, CreatedAt = DateTimeOffset.Now.ToString("O") });
                db.CreateTable<TestCouponConsumptionRow>();
                db.Insert(new TestCouponConsumptionRow { Id = "coupon-use", CouponId = "coupon", CouponVersion = 1, OrderCode = order.Code, ReservationId = "reservation", IdempotencyKey = "coupon-use-order", ConsumedAt = DateTimeOffset.Now.ToString("O") });
            }
            var store = new SqliteFinancialCorrectionStore(dbPath);
            var service = new FinancialCorrectionService(store, ctx.Auth, new ManagerApprovalService(ctx.Users, new PlainHasher()));
            var request = new FinancialCorrectionRequest(order.Code, FinancialCorrectionType.PartialRefund, 50_000m, PaymentMethod.Cash,
                [new(0, "coffee", "Cà phê", 1, 50_000m)], "Khách trả lại một ly", "refund-one");

            var first = await service.CorrectAsync(request);
            var retry = await service.CorrectAsync(request);
            Assert.Equal(first.Id, retry.Id);
            Assert.Single(await store.ByOrderAsync(order.Code));

            await service.CorrectAsync(request with { IdempotencyKey = "refund-two", Reason = "Khách trả ly còn lại" });
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CorrectAsync(request with { IdempotencyKey = "refund-over", Reason = "Không còn món để hoàn" }));
            var ledger = await new SqliteCashLedgerStore(dbPath).BySessionAsync(ctx.Session.Id);
            Assert.Equal(100_000m, CashLedgerCalculator.Summarize(ledger).CashRefunds);
            using (var db = new SQLiteConnection(dbPath))
            {
                Assert.Equal(0m, db.Table<TestInventoryMovementRow>().Where(x => x.ReferenceId == order.Code).ToList().Sum(x => x.QuantityDelta));
                var loyalty = db.Table<TestLoyaltyRow>().Where(x => x.OrderId == order.Code).ToList();
                Assert.Equal(0, loyalty.Sum(x => x.Points));
                Assert.Equal(4, loyalty.Count(x => x.Type == (int)LoyaltyLedgerEntryType.Reverse));
                Assert.Equal(20, loyalty.Where(x => x.Type == (int)LoyaltyLedgerEntryType.Reverse).Sum(x => Math.Abs(x.Points)));
                Assert.Single(db.Table<TestCouponReversalRow>().Where(x => x.OrderCode == order.Code).ToList());
            }

            var corrections = await store.ByOrderAsync(order.Code);
            var report = DailyRevenueReportBuilder.Build(new(DateOnly.FromDateTime(DateTime.Today)), [order], [], DateTimeOffset.Now, corrections);
            Assert.Equal(100_000m, report.FinancialAdjustmentTotal);
            Assert.Equal(0m, report.NetRevenue);
            var closeStore = new TestCloseShiftStore(ctx.Session);
            var closeDraft = await new CloseShiftService(orders, closeStore, closeStore, ctx.Auth, null, store).DraftCurrentAsync();
            Assert.Equal(100_000m, closeDraft.GrossRevenue);
            Assert.Equal(100_000m, closeDraft.GrossRevenue - closeDraft.NetRevenue);
            Assert.Equal(1, closeDraft.RefundedOrderCount);
        }
        finally { TryDelete(root); }
    }

    [Fact]
    public async Task Cash_ledger_reverses_instead_of_editing_and_expected_cash_reconciles()
    {
        var root = TempDirectory();
        try
        {
            var ctx = await AuthContext.CreateAsync();
            var store = new SqliteCashLedgerStore(Path.Combine(root, "pos.db3"));
            var service = new CashLedgerService(store, ctx.Auth, new ManagerApprovalService(ctx.Users, new PlainHasher()));
            await store.AddAsync(new("opening", CashMovementType.OpeningCash, 500_000m, "Tiền đầu ca", "Mở ca", ctx.Auth.User!.Id, ctx.Auth.User.DisplayName, ctx.Session.Id, DateTimeOffset.Now, IdempotencyKey: "opening"));
            var paidIn = await service.RecordAsync(CashMovementType.PaidIn, 100_000m, "Bổ sung", "Bổ sung tiền lẻ");
            await service.RecordAsync(CashMovementType.PaidOut, 20_000m, "Mua gấp", "Mua đá");
            await service.ReverseAsync(paidIn.Id, "Ghi nhận nhầm két");

            var movements = await service.CurrentSessionAsync();
            var summary = CashLedgerCalculator.Summarize(movements);
            Assert.Equal(480_000m, summary.ExpectedCash);
            Assert.Contains(movements, x => x.ReversesMovementId == paidIn.Id);
            Assert.Contains(movements, x => x.Id == paidIn.Id);
            var retry = await service.ReverseAsync(paidIn.Id, "Retry an toàn");
            Assert.Equal(movements.Single(x => x.ReversesMovementId == paidIn.Id).Id, retry.Id);
        }
        finally { TryDelete(root); }
    }

    private static Order PaidOrder(string code, WorkSession session, int quantity) => new(code, DateTimeOffset.Now,
        [new OrderItem("Cà phê", 50_000m, quantity, ProductId: "coffee")], 50_000m * quantity, 0, 0, 50_000m * quantity,
        PaymentMethod.Cash, 50_000m * quantity, 0, OrderStatus.Paid, CashierId: session.UserId, CashierName: session.DisplayName,
        WorkSessionId: session.Id, Payments: [new("payment-" + code, PaymentMethod.Cash, 50_000m * quantity, 50_000m * quantity, 0, PaymentLineStatus.Succeeded, PaymentConfirmationSource.Cash, DateTimeOffset.Now, session.UserId)]);
    private static string TempDirectory() { var path = Path.Combine(Path.GetTempPath(), "pos-commercial-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(path); return path; }
    private static void TryDelete(string path) { try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { } }

    [Table("proof")]
    private sealed class ProofRow { [PrimaryKey] public int Id { get; set; } public string Value { get; set; } = ""; }

    [Table("inventory_movements")]
    private sealed class TestInventoryMovementRow
    {
        [PrimaryKey] public string Id { get; set; } = ""; [Indexed] public string IngredientId { get; set; } = ""; [Indexed] public int Type { get; set; }
        public decimal QuantityDelta { get; set; } public decimal UnitCost { get; set; } public string Reason { get; set; } = ""; [Indexed] public string? ReferenceId { get; set; }
        [Indexed] public string? SupplierId { get; set; } [Indexed] public string ActorId { get; set; } = ""; [Indexed] public string? WorkSessionId { get; set; }
        [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = ""; [Indexed] public string CreatedAt { get; set; } = "";
    }
    [Table("loyalty_ledger_entries")]
    private sealed class TestLoyaltyRow
    {
        [PrimaryKey] public string Id { get; set; } = ""; [Indexed] public string CustomerId { get; set; } = ""; [Indexed] public string OrderId { get; set; } = "";
        public int Type { get; set; } [Indexed(Unique = true)] public string? ReservationId { get; set; } public int Points { get; set; } public decimal MonetaryValue { get; set; }
        [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = ""; public string ActorId { get; set; } = ""; public string WorkSessionId { get; set; } = "";
        public string Reason { get; set; } = ""; public string CreatedAt { get; set; } = "";
    }

    [Table("coupon_consumptions")]
    private sealed class TestCouponConsumptionRow
    {
        [PrimaryKey] public string Id { get; set; } = ""; [Indexed] public string CouponId { get; set; } = ""; public int CouponVersion { get; set; }
        [Indexed] public string OrderCode { get; set; } = ""; [Indexed] public string ReservationId { get; set; } = "";
        [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = ""; public string ConsumedAt { get; set; } = "";
    }
    [Table("coupon_reversals")]
    private sealed class TestCouponReversalRow
    {
        [PrimaryKey] public string Id { get; set; } = ""; [Indexed(Unique = true)] public string ConsumptionId { get; set; } = "";
        [Indexed] public string OrderCode { get; set; } = ""; public string FinancialCorrectionId { get; set; } = ""; public string Reason { get; set; } = ""; public string CreatedAt { get; set; } = "";
    }

    [Table("orders")]
    private sealed class OldOrderRow
    {
        [PrimaryKey] public string Code { get; set; } = "";
        [Indexed] public string PlacedAt { get; set; } = "";
        [Indexed] public string PlacedDate { get; set; } = "";
        public string ItemsJson { get; set; } = "[]";
        public decimal Subtotal { get; set; }
        public decimal DiscountTotal { get; set; }
        public decimal NetSubtotal { get; set; }
        public decimal VatRate { get; set; }
        public decimal Tax { get; set; }
        public decimal Total { get; set; }
        public string AdjustmentsJson { get; set; } = "[]";
        public string CustomerSnapshotJson { get; set; } = "";
        public int Method { get; set; }
        public decimal Tendered { get; set; }
        public decimal Change { get; set; }
        public int Status { get; set; }
        public string PaymentsJson { get; set; } = "[]";
        public string Customer { get; set; } = "";
        public string Note { get; set; } = "";
        public string? CashierId { get; set; }
        public string CashierName { get; set; } = "";
        public string? WorkSessionId { get; set; }
        public string? RoleId { get; set; }
        public string RoleName { get; set; } = "";
        public static OldOrderRow From(Order order) => new()
        {
            Code = order.Code, PlacedAt = order.PlacedAt.ToString("O"), PlacedDate = DateOnly.FromDateTime(order.PlacedAt.LocalDateTime).ToString("yyyy-MM-dd"),
            ItemsJson = System.Text.Json.JsonSerializer.Serialize(order.Items), Subtotal = order.Subtotal, NetSubtotal = order.NetSubtotal,
            VatRate = order.VatRate, Tax = order.Tax, Total = order.Total, Method = (int)order.Method, Tendered = order.Tendered,
            Change = order.Change, Status = (int)order.Status, PaymentsJson = System.Text.Json.JsonSerializer.Serialize(order.Payments),
            CashierId = order.CashierId, CashierName = order.CashierName, WorkSessionId = order.WorkSessionId
        };
    }

    private sealed class AuthContext
    {
        public required AuthSession Auth { get; init; }
        public required MemoryUserStore Users { get; init; }
        public required WorkSession Session { get; init; }
        public static async Task<AuthContext> CreateAsync()
        {
            var users = new MemoryUserStore(); var sessions = new MemorySessionStore(); var auth = new AuthSession(users, sessions, new PlainHasher());
            await auth.SetupAdministratorAsync("Admin", "administrator", "StrongPass!1");
            await auth.LoginAsync("administrator", "StrongPass!1");
            await auth.OpenShiftAsync(WorkShift.Morning, 500_000);
            return new() { Auth = auth, Users = users, Session = auth.WorkSession! };
        }
    }
    private sealed class PlainHasher : IPasswordHasher { public string Hash(string password) => password; public bool Verify(string password, string encodedHash) => password == encodedHash; public bool NeedsRehash(string encodedHash) => false; }
    private sealed class MemoryUserStore : IUserStore
    {
        private UserAccount? _user;
        public Task<int> CountAsync() => Task.FromResult(_user is null ? 0 : 1);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_user is null ? [] : [_user]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult(_user?.NormalizedUsername == normalizedUsername ? _user : null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) { if (_user is not null) return Task.FromResult(false); _user = user; return Task.FromResult(true); }
        public Task SaveAsync(UserAccount user) { _user = user; return Task.CompletedTask; }
    }
    private sealed class TestCloseShiftStore(WorkSession session) : IWorkSessionStore, ICloseShiftStore
    {
        public Task SaveAsync(WorkSession value) => Task.CompletedTask;
        public Task<WorkSession?> FindAsync(string id) => Task.FromResult<WorkSession?>(id == session.Id ? session : null);
        public Task MarkClosedAsync(string id, DateTimeOffset closedAt, string closedByUserId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<CloseShiftReport?> FindBySessionAsync(string workSessionId, CancellationToken cancellationToken = default) => Task.FromResult<CloseShiftReport?>(null);
        public Task<IReadOnlyList<CloseShiftReport>> ByBusinessDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<CloseShiftReport>>([]);
        public Task<CloseShiftReport> SaveClosedAsync(CloseShiftReport report, CancellationToken cancellationToken = default) => Task.FromResult(report);
    }

    private sealed class MemorySessionStore : IWorkSessionStore
    {
        private WorkSession? _session;
        public Task SaveAsync(WorkSession session) { _session = session; return Task.CompletedTask; }
        public Task<WorkSession?> FindAsync(string id) => Task.FromResult(_session?.Id == id ? _session : null);
        public Task MarkClosedAsync(string id, DateTimeOffset closedAt, string closedByUserId, CancellationToken cancellationToken = default) { if (_session?.Id == id) _session = _session with { Status = WorkSessionStatus.Closed, ClosedAt = closedAt }; return Task.CompletedTask; }
    }
}
