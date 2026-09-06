namespace Pos.Core;

public enum PreparationLineStatus { New, Sent, InProgress, Ready, Served, Cancelled }

public enum KitchenTicketKind { New, Add, Cancel, Reprint }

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
    string SafeError = "")
{
    public bool IsReprint => Kind == KitchenTicketKind.Reprint;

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

    public static IReadOnlyList<KitchenTicket> FromCart(Cart cart, IReadOnlyList<KitchenStation> stations, string orderCode, string actorId, string? workSessionId = null)
    {
        if (cart.IsEmpty) throw new InvalidOperationException("Giỏ hàng đang trống.");
        if (string.IsNullOrWhiteSpace(orderCode)) throw new InvalidOperationException("Thiếu mã order để gửi bếp/bar.");
        var activeStations = stations.Where(station => !station.IsArchived).ToArray();
        var defaultStation = activeStations.FirstOrDefault(station => station.IsDefault) ?? activeStations.FirstOrDefault();
        if (defaultStation is null) throw new InvalidOperationException("Chưa cấu hình quầy nhận món.");

        return cart.Lines
            .Where(line => line.Quantity > 0 && line.PreparationStatus == PreparationLineStatus.New)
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
                string.IsNullOrWhiteSpace(workSessionId) ? null : workSessionId.Trim()))
            .ToArray();
    }

    private static KitchenStation StationFor(string category, IReadOnlyList<KitchenStation> stations, KitchenStation defaultStation) =>
        stations.FirstOrDefault(station => station.CategoryNames.Any(item => string.Equals(item, category, StringComparison.CurrentCultureIgnoreCase))) ?? defaultStation;

    private static KitchenTicketLine ToLine(CartLine line) => new(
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

public interface IKitchenTicketStore
{
    Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false);
    Task SaveStationAsync(KitchenStation station);
    Task ArchiveStationAsync(string stationId);
    Task SaveTicketAsync(KitchenTicket ticket);
    Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode);
    Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100);
}
