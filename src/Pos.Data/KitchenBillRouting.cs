using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("kitchen_bill_baselines")]
internal sealed class KitchenBillBaselineRow
{
    [PrimaryKey] public string OrderCode { get; set; } = "";
    public string TicketsJson { get; set; } = "[]";
    public string ExcludedIdsJson { get; set; } = "[]";
}

/// <summary>Reassigns sent quantities without re-sending them. Original preparation tickets/progress are never rewritten.</summary>
internal static class KitchenBillRouting
{
    internal static IReadOnlyList<KitchenTicket> Effective(SQLiteConnection connection, string code)
    {
        var raw = connection.Table<KitchenTicketRow>().Where(row => row.OrderCode == code).ToList();
        var baseline = connection.Find<KitchenBillBaselineRow>(code);
        var excluded = baseline is null ? [] : JsonSerializer.Deserialize<HashSet<string>>(baseline.ExcludedIdsJson)!;
        var previous = baseline is null ? [] : JsonSerializer.Deserialize<List<KitchenTicket>>(baseline.TicketsJson)!;
        return previous.Concat(raw.Where(row => !excluded.Contains(row.Id)).Select(SqliteKitchenTicketStore.ToTicket))
            .Where(ticket => ticket.Kind != KitchenTicketKind.Routing).ToArray();
    }

    private static void Set(SQLiteConnection connection, string code, IEnumerable<KitchenTicket> history)
    {
        connection.InsertOrReplace(new KitchenBillBaselineRow { OrderCode = code,
            TicketsJson = JsonSerializer.Serialize(history.Select(ticket => ticket with { OrderCode = code })),
            ExcludedIdsJson = JsonSerializer.Serialize(connection.Table<KitchenTicketRow>().Where(row => row.OrderCode == code).ToList().Select(row => row.Id)) });
    }

    internal static void Merge(SQLiteConnection connection, OpenBill target, IReadOnlyList<OpenBill> sources, string actor, string? shift)
    {
        var history = Effective(connection, target.OrderCode).Concat(sources.SelectMany(source => Effective(connection, source.OrderCode))).ToArray();
        Set(connection, target.OrderCode, history);
        foreach (var source in sources) Notice(connection, source, target, actor, shift, "GỘP BILL · không làm lại món");
    }

    internal static void Split(SQLiteConnection connection, OpenBill source, OpenBill target, string actor, string? shift)
    {
        var history = Effective(connection, source.OrderCode).Where(ticket => ticket.Kind != KitchenTicketKind.Reprint).ToArray();
        static string Key(KitchenTicketLine line) => JsonSerializer.Serialize(new { line.ProductId, line.ProductName, line.Options, line.Note });
        var needed = target.RestoreCart().Lines.Select(KitchenTicket.ToLine).GroupBy(Key).ToDictionary(group => group.Key, group => group.Sum(line => line.Quantity));
        var original = new List<KitchenTicket>();
        var transferred = new List<KitchenTicket>();
        foreach (var group in history.SelectMany(ticket => ticket.Lines.Select(line => new { ticket, line }))
            .GroupBy(value => (value.ticket.StationId, Key(value.line))))
        {
            var sample = group.First();
            var quantity = group.Sum(value => (value.ticket.Kind == KitchenTicketKind.Cancel ? -1 : 1) * value.line.Quantity);
            if (quantity <= 0) continue;
            var take = Math.Min(quantity, needed.GetValueOrDefault(group.Key.Item2));
            needed[group.Key.Item2] = needed.GetValueOrDefault(group.Key.Item2) - take;
            var ticket = sample.ticket with { Kind = KitchenTicketKind.New };
            if (take > 0) transferred.Add(ticket with { Lines = [sample.line with { Quantity = take }] });
            if (quantity > take) original.Add(ticket with { Lines = [sample.line with { Quantity = quantity - take }] });
        }
        Set(connection, source.OrderCode, original);
        Set(connection, target.OrderCode, transferred);
        Notice(connection, source, target, actor, shift, "TÁCH BILL · không làm lại món");
    }

    internal static void Notice(SQLiteConnection connection, OpenBill source, OpenBill target, string actor, string? shift, string action)
    {
        if (Effective(connection, source.OrderCode).Count == 0 && Effective(connection, target.OrderCode).Count == 0) return;
        var cart = target.RestoreCart();
        var ticket = new KitchenTicket("route-" + Guid.NewGuid().ToString("N"), target.OrderCode, cart.DiningTable?.TableName,
            "routing", "Điều phối phục vụ", KitchenTicketKind.Routing, cart.Lines.Select(KitchenTicket.ToLine).ToArray(),
            DateTimeOffset.UtcNow, actor, shift, ServiceMode: ServiceModes.Token(cart.SalesChannel), SafeError: $"{action}: {source.OrderCode} ({ServiceModes.Label(source.RestoreCart())}) → {target.OrderCode} ({ServiceModes.Label(cart)}). Trạng thái chế biến giữ trên phiếu gốc.");
        connection.Insert(SqliteKitchenTicketStore.ToRow(ticket));
    }
}
