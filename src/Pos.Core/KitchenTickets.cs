namespace Pos.Core;

public enum PreparationLineStatus { New, Sent, InProgress, Ready, Served, Cancelled }

public enum KitchenTicketKind { New, Add, Cancel, Reprint, Routing }

public sealed record KitchenStation(
    string Id,
    string Name,
    IReadOnlyList<string> CategoryNames,
    bool IsDefault = false,
    bool IsArchived = false)
{
    public static KitchenStation Create(string name, IReadOnlyList<string>? categoryNames = null, bool isDefault = false) =>
        new("station-" + Guid.NewGuid().ToString("N"), NormalizeName(name), NormalizeCategories(categoryNames), isDefault);

    public static string NormalizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Tên quầy không được để trống.");
        return name.Trim();
    }

    public static IReadOnlyList<string> NormalizeCategories(IReadOnlyList<string>? categories) =>
        (categories ?? [])
            .Select(category => category.Trim())
            .Where(category => !string.IsNullOrWhiteSpace(category))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(category => category, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
}

public sealed record KitchenTicketLine(
    string Id,
    string ProductId,
    string ProductName,
    int Quantity,
    IReadOnlyList<string> Options,
    string Note,
    PreparationLineStatus Status = PreparationLineStatus.Sent);

public sealed record KitchenLineProgress(string TicketId, string LineId, PreparationLineStatus Status,
    string ActorId, string? WorkSessionId, DateTimeOffset OccurredAt);

public sealed record KitchenTicket(
    string Id,
    string OrderCode,
    string? TableName,
    string StationId,
    string StationName,
    KitchenTicketKind Kind,
    IReadOnlyList<KitchenTicketLine> Lines,
    DateTimeOffset SentAt,
    string ActorId,
    string? WorkSessionId = null,
    int PrintAttemptCount = 0,
    PrintJobState PrintState = PrintJobState.Queued,
    string SafeError = "",
    // Bounded service-mode token captured at creation ("takeaway" | "dinein" | "delivery"). A ticket can exist for a
    // cart that was never saved as a bill, so the mode cannot be derived later. Legacy tickets have null.
    string? ServiceMode = null)
{
    public bool IsReprint => Kind == KitchenTicketKind.Reprint;

    /// <summary>`Mang đi`, `Tại chỗ`, `Giao hàng` or the table name; legacy tickets without a mode read as before.</summary>
    public string ServiceLabel => ServiceMode is null
        ? (string.IsNullOrWhiteSpace(TableName) ? ServiceModes.TakeawayLabel : TableName)
        : ServiceModes.Label(ServiceModes.FromToken(ServiceMode), TableName);

    public KitchenTicket ReprintCopy(string actorId, string? workSessionId = null) => this with
    {
        Id = "ticket-" + Guid.NewGuid().ToString("N"),
        Kind = KitchenTicketKind.Reprint,
        SentAt = DateTimeOffset.Now,
        ActorId = RequireActor(actorId),
        WorkSessionId = string.IsNullOrWhiteSpace(workSessionId) ? null : workSessionId.Trim(),
        PrintAttemptCount = 0,
        PrintState = PrintJobState.Queued,
        SafeError = "",
    };

    public static IReadOnlyList<KitchenTicket> FromCart(Cart cart, IReadOnlyList<KitchenStation> stations, string orderCode, string actorId, string? workSessionId = null,
        IReadOnlyList<KitchenTicket>? history = null)
    {
        if (cart.IsEmpty && (history is null || history.Count == 0)) throw new InvalidOperationException("Giỏ hàng đang trống.");
        if (string.IsNullOrWhiteSpace(orderCode)) throw new InvalidOperationException("Thiếu mã order để gửi bếp/bar.");
        var activeStations = stations.Where(station => !station.IsArchived).ToArray();
        var defaultStation = activeStations.FirstOrDefault(station => station.IsDefault) ?? activeStations.FirstOrDefault();
        if (defaultStation is null) throw new InvalidOperationException("Chưa cấu hình quầy nhận món.");

        var desired = cart.Lines
            .Where(line => line.Quantity > 0 && (history is not null || line.PreparationStatus == PreparationLineStatus.New))
            .GroupBy(line => StationFor(line.Product.Category, activeStations, defaultStation))
            .Select(group => new KitchenTicket(
                "ticket-" + Guid.NewGuid().ToString("N"),
                orderCode.Trim(),
                cart.DiningTable?.TableName,
                group.Key.Id,
                group.Key.Name,
                KitchenTicketKind.New,
                group.Select(ToLine).ToArray(),
                DateTimeOffset.Now,
                RequireActor(actorId),
                string.IsNullOrWhiteSpace(workSessionId) ? null : workSessionId.Trim(),
                ServiceMode: ServiceModes.Token(cart.SalesChannel)))
            .ToArray();
        if (history is null) return desired;
        return Changes(desired, history.Where(ticket => ticket.OrderCode == orderCode.Trim() && ticket.Kind != KitchenTicketKind.Routing).ToArray(),
            orderCode.Trim(), cart.DiningTable?.TableName, RequireActor(actorId), workSessionId, ServiceModes.Token(cart.SalesChannel));
    }

    private static IReadOnlyList<KitchenTicket> Changes(IReadOnlyList<KitchenTicket> desired,
        IReadOnlyList<KitchenTicket> history, string orderCode, string? tableName, string actorId, string? workSessionId, string serviceMode)
    {
        static string Key(KitchenTicket ticket, KitchenTicketLine line) => System.Text.Json.JsonSerializer.Serialize(
            new { ticket.StationId, line.ProductId, line.ProductName, line.Options, line.Note });
        var previous = history.Where(ticket => ticket.Kind != KitchenTicketKind.Reprint)
            .SelectMany(ticket => ticket.Lines.Select(line => new { Ticket = ticket, Line = line }))
            .GroupBy(value => Key(value.Ticket, value.Line)).ToDictionary(group => group.Key,
                group => group.Sum(value => (value.Ticket.Kind == KitchenTicketKind.Cancel ? -1 : 1) * value.Line.Quantity));
        var current = desired.SelectMany(ticket => ticket.Lines.Select(line => new { Ticket = ticket, Line = line }))
            .GroupBy(value => Key(value.Ticket, value.Line)).ToDictionary(group => group.Key, group => group.Sum(value => value.Line.Quantity));
        var samples = desired.Concat(history.Where(ticket => ticket.Kind != KitchenTicketKind.Reprint))
            .SelectMany(ticket => ticket.Lines.Select(line => new { Ticket = ticket, Line = line }))
            .DistinctBy(value => Key(value.Ticket, value.Line));
        var changes = samples.Select(value => new
        {
            value.Ticket, value.Line,
            Delta = current.GetValueOrDefault(Key(value.Ticket, value.Line)) - previous.GetValueOrDefault(Key(value.Ticket, value.Line))
        }).Where(value => value.Delta != 0);
        return changes.GroupBy(value => new { value.Ticket.StationId, value.Ticket.StationName, Cancel = value.Delta < 0 })
            .Select(group => new KitchenTicket("ticket-" + Guid.NewGuid().ToString("N"), orderCode, tableName,
                group.Key.StationId, group.Key.StationName,
                group.Key.Cancel ? KitchenTicketKind.Cancel : history.Count == 0 ? KitchenTicketKind.New : KitchenTicketKind.Add,
                group.Select(value => value.Line with { Id = "line-" + Guid.NewGuid().ToString("N"),
                    Quantity = Math.Abs(value.Delta), Status = group.Key.Cancel ? PreparationLineStatus.Cancelled : PreparationLineStatus.Sent }).ToArray(),
                DateTimeOffset.Now, actorId, workSessionId, ServiceMode: serviceMode)).ToArray();
    }

    private static KitchenStation StationFor(string category, IReadOnlyList<KitchenStation> stations, KitchenStation defaultStation) =>
        stations.FirstOrDefault(station => station.CategoryNames.Any(item => string.Equals(item, category, StringComparison.CurrentCultureIgnoreCase))) ?? defaultStation;

    public static KitchenTicketLine ToLine(CartLine line) => new(
        "line-" + Guid.NewGuid().ToString("N"),
        line.Product.Id,
        line.Product.Name,
        line.Quantity,
        LineOptions(line),
        line.Note,
        PreparationLineStatus.Sent);

    private static IReadOnlyList<string> LineOptions(CartLine line)
    {
        if (line.IsCombo)
        {
            return line.ComboComponents
                .Select(component => $"{component.SlotLabel}: {component.ProductName}" + (component.SelectedOptions.Count == 0 ? "" : " · " + string.Join(" · ", component.SelectedOptions.Select(option => option.ValueLabel))))
                .ToArray();
        }

        return line.SelectedOptions.Select(option => $"{option.GroupLabel}: {option.ValueLabel}").ToArray();
    }

    private static string RequireActor(string actorId)
    {
        if (string.IsNullOrWhiteSpace(actorId)) throw new InvalidOperationException("Thiếu người gửi ticket.");
        return actorId.Trim();
    }
}

public sealed class KitchenTicketDispatchService(IKitchenTicketStore tickets, Func<Task<LicenseStatus>>? getLicense = null)
{
    public async Task<IReadOnlyList<KitchenTicket>> SendChangesAsync(
        Cart cart,
        string orderCode,
        string actorId,
        string? workSessionId = null)
    {
        _ = getLicense; // Licence enforcement removed (owner decision 2026-10-26).
        var stations = await tickets.StationsAsync();
        var history = await tickets.TicketsByOrderAsync(orderCode);
        var batch = KitchenTicket.FromCart(cart, stations, orderCode, actorId, workSessionId, history);
        await tickets.SaveTicketsAsync(batch);
        // Keep every line retryable until the complete immutable batch is durable.
        cart.MarkPreparationSent(cart.Lines.Where(line => line.PreparationStatus == PreparationLineStatus.New).ToArray());
        return batch;
    }
}

public interface IKitchenTicketStore
{
    Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false);
    Task SaveStationAsync(KitchenStation station);
    Task ArchiveStationAsync(string stationId);
    Task SaveTicketAsync(KitchenTicket ticket);
    Task SaveTicketsAsync(IReadOnlyList<KitchenTicket> tickets);
    Task SetLineProgressAsync(string ticketId, string lineId, PreparationLineStatus status, string actorId, string? workSessionId = null);
    Task<IReadOnlyList<KitchenLineProgress>> ProgressAsync(string ticketId);
    Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode);
    Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100);
}
