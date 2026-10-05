using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("payment_provider_evidence")]
internal sealed class PaymentProviderEvidenceRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Provider { get; set; } = "";
    [Indexed] public string BusinessDate { get; set; } = "";
    public string TransactionId { get; set; } = "";
    public string EvidenceJson { get; set; } = "";
    public string ImportedAt { get; set; } = "";
}

[Table("payment_reconciliation_runs")]
internal sealed class PaymentReconciliationRunRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string BusinessDate { get; set; } = "";
    [Indexed] public string Provider { get; set; } = "";
    [Indexed] public string CreatedAt { get; set; } = "";
}

[Table("payment_reconciliation_entries")]
internal sealed class PaymentReconciliationEntryRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string RunId { get; set; } = "";
    public string EntryJson { get; set; } = "";
}

[Table("payment_reconciliation_resolutions")]
internal sealed class PaymentReconciliationResolutionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string EntryId { get; set; } = "";
    public int Resolution { get; set; }
    public string Reason { get; set; } = "";
    public string ActorId { get; set; } = "";
    [Indexed] public string CreatedAt { get; set; } = "";
}

public sealed class SqlitePaymentReconciliationStore : IPaymentReconciliationStore
{
    private readonly SQLiteAsyncConnection _db;
    private readonly Func<DateTimeOffset> _now;
    private readonly SemaphoreSlim _readyLock = new(1, 1);
    private bool _ready;

    public SqlitePaymentReconciliationStore(string databasePath, Func<DateTimeOffset>? now = null)
    {
        _db = new SQLiteAsyncConnection(databasePath, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
        _now = now ?? (() => DateTimeOffset.Now);
    }

    public async Task<PaymentSession?> ApplyVerifiedProviderResultAsync(ProviderTransactionEvidence evidence,
        PaymentVerificationLevel verification, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        if (verification == PaymentVerificationLevel.Unverified)
            throw new InvalidOperationException("Callback chưa được xác minh.");
        var normalized = NormalizeEvidence(evidence.Provider, [evidence]).Single();
        await PersistEvidenceAsync(normalized);
        PaymentSession? updated = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var matches = connection.Table<PaymentAttemptIndexRow>()
                .Where(row => row.Provider == normalized.Provider && row.ProviderReference == normalized.ReferenceToken)
                .ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("Tham chiếu provider trùng nhiều payment attempt.");
            var matchingAttemptId = matches.Length == 0 ? "" : matches[0].Id;
            var duplicateTransaction = connection.Table<PaymentAttemptIndexRow>()
                .FirstOrDefault(row => row.ProviderTransactionId == normalized.TransactionId
                    && row.Id != matchingAttemptId);
            if (duplicateTransaction is not null)
                throw new InvalidOperationException("Mã giao dịch provider đã thuộc payment attempt khác.");
            if (matches.Length == 0) return;

            var index = matches[0];
            var row = connection.Find<PaymentSessionRow>(index.SessionId)
                ?? throw new InvalidOperationException("Không tìm thấy phiên thanh toán của callback.");
            var session = JsonSerializer.Deserialize<PaymentSession>(row.SessionJson)
                ?? throw new InvalidOperationException("Không đọc được phiên thanh toán.");
            var attempt = session.Lines.SelectMany(line => line.Attempts).Single(item => item.Id == index.Id);
            if (attempt.Status == PaymentAttemptStatus.Succeeded)
            {
                if (attempt.ProviderTransactionId != normalized.TransactionId)
                    throw new InvalidOperationException("Payment attempt đã được xác minh bằng giao dịch khác.");
                updated = session;
                return;
            }
            updated = session.ApplyProviderResult(attempt.Id,
                new PaymentProviderResult(PaymentAttemptStatus.Succeeded, attempt.ProviderReference,
                    normalized.TransactionId, Amount: normalized.Amount, Currency: normalized.Currency,
                    SafeMetadata: normalized.SafeMetadata, Verification: verification), _now());
            SqliteOrderStore.SaveSession(connection, updated, committingOrder: false);
        });
        return updated;
    }

    public async Task<PaymentReconciliationSummary> ReconcileAsync(DateOnly businessDate, string provider,
        IReadOnlyList<ProviderTransactionEvidence> transactions, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var key = provider.Trim();
        if (key.Length == 0) throw new InvalidOperationException("Provider đối soát là bắt buộc.");
        var dateKey = businessDate.ToString("yyyy-MM-dd");
        var storedEvidence = (await _db.Table<PaymentProviderEvidenceRow>().Where(x => x.BusinessDate == dateKey).ToListAsync())
            .Where(x => string.Equals(x.Provider, key, StringComparison.OrdinalIgnoreCase))
            .Select(x => JsonSerializer.Deserialize<ProviderTransactionEvidence>(x.EvidenceJson)
                ?? throw new InvalidOperationException("Không đọc được bằng chứng provider."));
        var evidence = NormalizeEvidence(key, storedEvidence.Concat(transactions));
        if (evidence.Any(item => DateOnly.FromDateTime(item.OccurredAt.LocalDateTime) != businessDate))
            throw new InvalidOperationException("Provider trả giao dịch ngoài ngày đối soát đã chọn.");
        var sessions = (await _db.Table<PaymentSessionRow>().ToListAsync())
            .Select(x => JsonSerializer.Deserialize<PaymentSession>(x.SessionJson))
            .Where(x => x is not null)
            .Cast<PaymentSession>()
            .ToArray();
        var expected = sessions.SelectMany(session => session.Lines.SelectMany(line => line.Attempts
                .Where(attempt => string.Equals(attempt.Provider, key, StringComparison.OrdinalIgnoreCase)
                    && DateOnly.FromDateTime((attempt.CreatedAt ?? session.CreatedAt).LocalDateTime) == businessDate)
                .Select(attempt => (Session: session, Line: line, Attempt: attempt))))
            .ToArray();
        var fingerprint = Fingerprint(businessDate, key, expected, evidence);
        var runId = $"recon-{fingerprint}";
        var createdAt = _now();
        var entries = BuildEntries(runId, businessDate, key, createdAt, expected, evidence);

        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var item in evidence)
            {
                var id = $"{key}:{item.TransactionId}";
                var json = JsonSerializer.Serialize(item);
                var existing = connection.Find<PaymentProviderEvidenceRow>(id);
                if (existing is not null && existing.EvidenceJson != json)
                    throw new InvalidOperationException("Mã giao dịch provider đã tồn tại với bằng chứng khác.");
                if (existing is null)
                    connection.Insert(new PaymentProviderEvidenceRow
                    {
                        Id = id,
                        Provider = key,
                        BusinessDate = businessDate.ToString("yyyy-MM-dd"),
                        TransactionId = item.TransactionId,
                        EvidenceJson = json,
                        ImportedAt = createdAt.ToString("O")
                    });
            }
            if (connection.Find<PaymentReconciliationRunRow>(runId) is null)
            {
                connection.Insert(new PaymentReconciliationRunRow
                {
                    Id = runId,
                    BusinessDate = businessDate.ToString("yyyy-MM-dd"),
                    Provider = key,
                    CreatedAt = createdAt.ToString("O")
                });
                foreach (var entry in entries)
                    connection.Insert(new PaymentReconciliationEntryRow { Id = entry.Id, RunId = runId, EntryJson = JsonSerializer.Serialize(entry) });
            }
        });
        return (await ReadRunAsync(runId))!;
    }

    public async Task<IReadOnlyList<string>> ExpectedProviderReferencesAsync(
        DateOnly businessDate,
        string provider,
        CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var key = provider.Trim();
        var sessions = (await _db.Table<PaymentSessionRow>().ToListAsync())
            .Select(row => JsonSerializer.Deserialize<PaymentSession>(row.SessionJson))
            .Where(session => session is not null)
            .Cast<PaymentSession>();
        return sessions
            .SelectMany(session => session.Lines.SelectMany(line => line.Attempts
                .Where(attempt => string.Equals(attempt.Provider, key, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(attempt.ProviderReference)
                    && DateOnly.FromDateTime((attempt.CreatedAt ?? session.CreatedAt).LocalDateTime) == businessDate)
                .Select(attempt => attempt.ProviderReference)))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    public async Task<PaymentReconciliationSummary?> LatestAsync(DateOnly businessDate, string provider, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var date = businessDate.ToString("yyyy-MM-dd");
        var rows = await _db.Table<PaymentReconciliationRunRow>().Where(x => x.BusinessDate == date).OrderByDescending(x => x.CreatedAt).ToListAsync();
        var run = rows.FirstOrDefault(x => string.Equals(x.Provider, provider.Trim(), StringComparison.OrdinalIgnoreCase));
        return run is null ? null : await ReadRunAsync(run.Id);
    }

    public async Task<PaymentReconciliationEntry> ResolveAsync(string entryId, PaymentReconciliationResolution resolution,
        string reason, string actorId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var cleanReason = Sanitize(reason, 500);
        if (cleanReason.Length < 5) throw new InvalidOperationException("Lý do xử lý đối soát phải có ít nhất 5 ký tự.");
        if (resolution is not (PaymentReconciliationResolution.Investigated or PaymentReconciliationResolution.AcceptedException))
            throw new InvalidOperationException("Kết quả xử lý đối soát không hợp lệ.");
        if (string.IsNullOrWhiteSpace(actorId)) throw new UnauthorizedAccessException();
        var row = await _db.FindAsync<PaymentReconciliationEntryRow>(entryId)
            ?? throw new InvalidOperationException("Không tìm thấy dòng đối soát.");
        var entry = JsonSerializer.Deserialize<PaymentReconciliationEntry>(row.EntryJson)
            ?? throw new InvalidOperationException("Không đọc được dòng đối soát.");
        if (entry.Status == PaymentReconciliationStatus.Matched)
            throw new InvalidOperationException("Dòng đã khớp không cần ghi nhận xử lý sai lệch.");
        var createdAt = _now();
        var id = Hash($"{entryId}|{(int)resolution}|{cleanReason}|{actorId}");
        await _db.RunInTransactionAsync(connection =>
        {
            if (connection.Find<PaymentReconciliationResolutionRow>(id) is null)
                connection.Insert(new PaymentReconciliationResolutionRow
                {
                    Id = id,
                    EntryId = entryId,
                    Resolution = (int)resolution,
                    Reason = cleanReason,
                    ActorId = actorId.Trim(),
                    CreatedAt = createdAt.ToString("O")
                });
        });
        var latest = (await _db.Table<PaymentReconciliationResolutionRow>().Where(x => x.EntryId == entryId).OrderByDescending(x => x.CreatedAt).ToListAsync()).First();
        return ApplyResolution(entry, latest);
    }

    private async Task PersistEvidenceAsync(ProviderTransactionEvidence evidence)
    {
        var evidenceId = $"{evidence.Provider}:{evidence.TransactionId}";
        var evidenceJson = JsonSerializer.Serialize(evidence);
        await _db.RunInTransactionAsync(connection =>
        {
            var existing = connection.Find<PaymentProviderEvidenceRow>(evidenceId);
            if (existing is not null && existing.EvidenceJson != evidenceJson)
                throw new InvalidOperationException("Mã giao dịch provider đã tồn tại với bằng chứng khác.");
            if (existing is null)
                connection.Insert(new PaymentProviderEvidenceRow
                {
                    Id = evidenceId,
                    Provider = evidence.Provider,
                    BusinessDate = DateOnly.FromDateTime(evidence.OccurredAt.LocalDateTime).ToString("yyyy-MM-dd"),
                    TransactionId = evidence.TransactionId,
                    EvidenceJson = evidenceJson,
                    ImportedAt = _now().ToString("O")
                });
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _readyLock.WaitAsync();
        try
        {
            if (_ready) return;
            await _db.CreateTableAsync<PaymentSessionRow>();
            await _db.CreateTableAsync<OpenBillRow>();
            await _db.CreateTableAsync<OpenBillAuditRow>();
            await SqliteLanBillEventJournal.PrepareAsync(_db);
            await _db.CreateTableAsync<PaymentAttemptIndexRow>();
            await BackfillPaymentAttemptProviderIndexAsync();
            await _db.CreateTableAsync<PaymentProviderEvidenceRow>();
            await _db.CreateTableAsync<PaymentReconciliationRunRow>();
            await _db.CreateTableAsync<PaymentReconciliationEntryRow>();
            await _db.CreateTableAsync<PaymentReconciliationResolutionRow>();
            _ready = true;
        }
        finally { _readyLock.Release(); }
    }

    private async Task BackfillPaymentAttemptProviderIndexAsync()
    {
        var incomplete = await _db.Table<PaymentAttemptIndexRow>().Where(row => row.Provider == "").ToListAsync();
        if (incomplete.Count == 0) return;
        var attempts = (await _db.Table<PaymentSessionRow>().ToListAsync())
            .Select(row => JsonSerializer.Deserialize<PaymentSession>(row.SessionJson))
            .Where(session => session is not null)
            .Cast<PaymentSession>()
            .SelectMany(session => session.Lines.SelectMany(line => line.Attempts))
            .ToDictionary(attempt => attempt.Id);
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var row in incomplete)
                if (attempts.TryGetValue(row.Id, out var attempt))
                {
                    row.Provider = attempt.Provider;
                    row.ProviderReference = attempt.ProviderReference;
                    connection.Update(row);
                }
        });
    }

    private async Task<PaymentReconciliationSummary?> ReadRunAsync(string runId)
    {
        var run = await _db.FindAsync<PaymentReconciliationRunRow>(runId);
        if (run is null) return null;
        var rows = await _db.Table<PaymentReconciliationEntryRow>().Where(x => x.RunId == runId).ToListAsync();
        var entries = rows.Select(x => JsonSerializer.Deserialize<PaymentReconciliationEntry>(x.EntryJson)!)
            .OrderBy(x => x.Status).ThenBy(x => x.OrderCode).ToArray();
        var ids = entries.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        var resolutions = (await _db.Table<PaymentReconciliationResolutionRow>().ToListAsync())
            .Where(x => ids.Contains(x.EntryId)).GroupBy(x => x.EntryId)
            .ToDictionary(x => x.Key, x => x.OrderByDescending(y => y.CreatedAt).First(), StringComparer.Ordinal);
        var resolved = entries.Select(x => resolutions.TryGetValue(x.Id, out var value) ? ApplyResolution(x, value) : x).ToArray();
        return new(run.Id, DateOnly.Parse(run.BusinessDate), run.Provider, DateTimeOffset.Parse(run.CreatedAt), resolved);
    }

    private static IReadOnlyList<ProviderTransactionEvidence> NormalizeEvidence(string provider, IEnumerable<ProviderTransactionEvidence> source)
    {
        var result = new List<ProviderTransactionEvidence>();
        foreach (var item in source)
        {
            if (!string.Equals(item.Provider, provider, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Bằng chứng giao dịch thuộc provider khác.");
            if (string.IsNullOrWhiteSpace(item.TransactionId)) throw new InvalidOperationException("Mã giao dịch provider là bắt buộc.");
            PaymentRules.RequireVnd(item.Amount, nameof(item.Amount), positive: true);
            if (item.Direction != "in" || !string.Equals(item.Currency, "VND", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Chỉ chấp nhận giao dịch tiền vào VND.");
            var existing = result.FirstOrDefault(x => x.TransactionId == item.TransactionId);
            if (existing is not null && JsonSerializer.Serialize(existing) != JsonSerializer.Serialize(item))
                throw new InvalidOperationException("Provider trả trùng mã giao dịch với dữ liệu khác nhau.");
            if (existing is null) result.Add(item with { Provider = provider, ReferenceToken = item.ReferenceToken.Trim().ToUpperInvariant() });
        }
        return result;
    }

    private static IReadOnlyList<PaymentReconciliationEntry> BuildEntries(string runId, DateOnly date, string provider, DateTimeOffset createdAt,
        IEnumerable<(PaymentSession Session, PaymentLine Line, PaymentAttempt Attempt)> expected,
        IReadOnlyList<ProviderTransactionEvidence> evidence)
    {
        var result = new List<PaymentReconciliationEntry>();
        var expectedList = expected.ToArray();
        foreach (var item in expectedList)
        {
            var matches = evidence.Where(x => string.Equals(x.ReferenceToken, item.Attempt.ProviderReference, StringComparison.OrdinalIgnoreCase)).ToArray();
            var status = matches.Length switch
            {
                0 => PaymentReconciliationStatus.Missing,
                > 1 => PaymentReconciliationStatus.Duplicate,
                _ when matches[0].Amount != item.Line.Amount => PaymentReconciliationStatus.AmountMismatch,
                _ => PaymentReconciliationStatus.Matched
            };
            result.Add(new PaymentReconciliationEntry(
                Hash($"{runId}|attempt|{item.Attempt.Id}"), runId, date, provider, status,
                item.Session.OrderCode, item.Session.Id, item.Attempt.Id, item.Attempt.ProviderReference,
                item.Line.Amount, matches.Sum(x => x.Amount), matches.Select(x => x.TransactionId).Order().ToArray(), createdAt));
        }
        var references = expectedList.Select(x => x.Attempt.ProviderReference).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var transaction in evidence.Where(x => !references.Contains(x.ReferenceToken)))
            result.Add(new PaymentReconciliationEntry(
                Hash($"{runId}|unexpected|{transaction.TransactionId}"), runId, date, provider, PaymentReconciliationStatus.Unexpected,
                "", "", "", transaction.ReferenceToken, 0m, transaction.Amount, [transaction.TransactionId], createdAt));
        return result;
    }

    private static string Fingerprint(DateOnly date, string provider,
        IEnumerable<(PaymentSession Session, PaymentLine Line, PaymentAttempt Attempt)> expected,
        IEnumerable<ProviderTransactionEvidence> evidence)
    {
        var local = expected.Select(x => $"{x.Attempt.Id}:{x.Attempt.ProviderReference}:{x.Line.Amount}").Order();
        var remote = evidence.Select(x => $"{x.TransactionId}:{x.ReferenceToken}:{x.Amount}:{x.Currency}:{x.Direction}:{x.AccountId}:{x.OccurredAt:O}").Order();
        return Hash($"{date:yyyy-MM-dd}|{provider}|{string.Join(';', local)}|{string.Join(';', remote)}");
    }

    private static PaymentReconciliationEntry ApplyResolution(PaymentReconciliationEntry entry, PaymentReconciliationResolutionRow value) => entry with
    {
        Resolution = (PaymentReconciliationResolution)value.Resolution,
        ResolutionReason = value.Reason,
        ResolvedBy = value.ActorId,
        ResolvedAt = DateTimeOffset.Parse(value.CreatedAt)
    };

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    private static string Sanitize(string value, int max) => new string(value
        .Select(character => character is '\r' or '\n' ? ' ' : character)
        .Where(character => !char.IsControl(character) && CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.Format)
        .Take(max).ToArray()).Trim();
}
