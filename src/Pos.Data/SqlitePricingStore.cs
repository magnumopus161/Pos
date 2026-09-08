using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("pricing_rules")]
internal sealed class PricingRuleRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string RuleType { get; set; } = "";
    [Indexed] public string Code { get; set; } = "";
    [Indexed] public int Status { get; set; }
    public int Version { get; set; }
    public int Priority { get; set; }
    public string UpdatedAt { get; set; } = "";
    public string RuleJson { get; set; } = "";
}

[Table("pricing_audit_events")]
internal sealed class PricingAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Action { get; set; } = "";
    [Indexed] public string RuleType { get; set; } = "";
    [Indexed] public string RuleId { get; set; } = "";
    public int RuleVersion { get; set; }
    [Indexed] public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    [Indexed] public string Timestamp { get; set; } = "";
    public string Reason { get; set; } = "";
    public string SafeSummary { get; set; } = "";
}

public sealed class SqlitePricingStore(string databasePath) : IPricingStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<PriceBook>> PriceBooksAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<PricingRuleRow>().Where(x => x.RuleType == "PriceBook").OrderByDescending(x => x.Priority).ToListAsync();
        return rows.Select(x => JsonSerializer.Deserialize<PriceBook>(x.RuleJson)).Where(x => x is not null).Cast<PriceBook>().ToList();
    }

    public async Task<IReadOnlyList<ServiceChargeRule>> ServiceChargesAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<PricingRuleRow>().Where(x => x.RuleType == "ServiceCharge").OrderByDescending(x => x.Priority).ToListAsync();
        return rows.Select(x => JsonSerializer.Deserialize<ServiceChargeRule>(x.RuleJson)).Where(x => x is not null).Cast<ServiceChargeRule>().ToList();
    }

    public async Task SavePriceBookAsync(PriceBook rule, UserAccount actor, string reason, CancellationToken cancellationToken = default)
    {
        EnsureManage(actor, reason);
        var validated = PricingRules.Validate(Stamp(rule));
        await SaveAsync("PriceBook", validated.Id, validated.Code, validated.Status, validated.Version, validated.Priority,
            validated.UpdatedAt, JsonSerializer.Serialize(validated), actor, reason, $"{validated.Code} v{validated.Version} · {validated.Prices.Count} món");
    }

    public async Task SaveServiceChargeAsync(ServiceChargeRule rule, UserAccount actor, string reason, CancellationToken cancellationToken = default)
    {
        EnsureManage(actor, reason);
        var validated = PricingRules.Validate(Stamp(rule));
        await SaveAsync("ServiceCharge", validated.Id, validated.Code, validated.Status, validated.Version, validated.Priority,
            validated.UpdatedAt, JsonSerializer.Serialize(validated), actor, reason, $"{validated.Code} v{validated.Version} · {validated.Value:0.##}");
    }

    public async Task AppendAuditAsync(PricingAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.InsertAsync(ToRow(auditEvent));
    }

    public async Task<IReadOnlyList<PricingAuditEvent>> AuditAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<PricingAuditRow>().OrderByDescending(x => x.Timestamp).Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    private async Task SaveAsync(string type, string id, string code, PricingRuleStatus status, int version, int priority,
        DateTimeOffset updatedAt, string json, UserAccount actor, string reason, string summary)
    {
        await ReadyAsync();
        var duplicate = (await _db.Table<PricingRuleRow>().Where(x => x.RuleType == type && x.Code == code).ToListAsync())
            .FirstOrDefault(x => x.Id != id);
        if (duplicate is not null) throw new InvalidOperationException("Mã rule đã tồn tại.");
        var existing = await _db.FindAsync<PricingRuleRow>(id);
        if (existing is not null && version < existing.Version) throw new InvalidOperationException("Không thể lưu phiên bản rule cũ hơn.");
        if (existing is not null && existing.Status == (int)PricingRuleStatus.Published && version == existing.Version && existing.RuleJson != json)
            throw new InvalidOperationException("Rule đã phát hành là bất biến; hãy tăng phiên bản trước khi sửa.");
        var action = existing is null ? "Create" : status == PricingRuleStatus.Published && existing.Status != (int)PricingRuleStatus.Published ? "Publish" : "Update";
        await _db.RunInTransactionAsync(connection =>
        {
            connection.InsertOrReplace(new PricingRuleRow
            {
                Id = id, RuleType = type, Code = code, Status = (int)status, Version = version,
                Priority = priority, UpdatedAt = updatedAt.ToString("O"), RuleJson = json
            });
            connection.Insert(ToRow(new PricingAuditEvent(Guid.NewGuid().ToString("N"), action, type, id, version,
                actor.Id, actor.DisplayName, updatedAt, reason.Trim(), summary)));
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<PricingRuleRow>();
        await _db.CreateTableAsync<PricingAuditRow>();
        _ready = true;
    }

    private static T Stamp<T>(T rule) where T : notnull => rule switch
    {
        PriceBook x => (T)(object)(x with { CreatedAt = x.CreatedAt == default ? DateTimeOffset.Now : x.CreatedAt, UpdatedAt = DateTimeOffset.Now }),
        ServiceChargeRule x => (T)(object)(x with { CreatedAt = x.CreatedAt == default ? DateTimeOffset.Now : x.CreatedAt, UpdatedAt = DateTimeOffset.Now }),
        _ => rule
    };

    private static void EnsureManage(UserAccount actor, string reason)
    {
        if (!actor.Permissions.Contains(PosPermission.PricingManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý bảng giá.");
        if (string.IsNullOrWhiteSpace(reason)) throw new InvalidOperationException("Lý do thay đổi rule là bắt buộc.");
    }

    private static PricingAuditRow ToRow(PricingAuditEvent x) => new()
    {
        Id = x.Id, Action = x.Action, RuleType = x.RuleType, RuleId = x.RuleId, RuleVersion = x.RuleVersion,
        ActorId = x.ActorId, ActorName = x.ActorName, Timestamp = x.Timestamp.ToString("O"), Reason = x.Reason, SafeSummary = x.SafeSummary
    };

    private static PricingAuditEvent FromRow(PricingAuditRow x) => new(x.Id, x.Action, x.RuleType, x.RuleId, x.RuleVersion,
        x.ActorId, x.ActorName, DateTimeOffset.Parse(x.Timestamp), x.Reason, x.SafeSummary);
}
