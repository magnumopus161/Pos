using System.Collections.Immutable;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record KitchenStationChoice(string Id, string Label);

public sealed partial record KitchenTicketLineRow(
    string TicketId,
    string LineId,
    int Quantity,
    string ProductName,
    string OptionsSummary,
    string Note,
    PreparationLineStatus Status,
    string StatusLabel,
    bool CanAdvance,
    string ActionLabel,
    PreparationLineStatus NextStatus);

public sealed partial record KitchenTicketCardRow(
    string Id,
    string OrderCode,
    string ServiceLabel,
    string StationName,
    string SentAtText,
    string ActorId,
    string KindLabel,
    string SafeError,
    bool HasSafeError,
    IImmutableList<KitchenTicketLineRow> Lines,
    KitchenTicket Ticket);

[ReactiveBindable]
public sealed partial class KitchenModel
{
    private readonly IKitchenTicketStore _tickets;
    private readonly IPosSession _auth;

    private IReadOnlyList<KitchenStation> _rawStations = [];
    private IReadOnlyList<KitchenTicket> _rawTickets = [];
    private readonly Dictionary<string, PreparationLineStatus> _progress = new(StringComparer.Ordinal);
    private string _stationId = "all";

    public KitchenModel(IKitchenTicketStore tickets, IPosSession auth)
    {
        _tickets = tickets ?? throw new ArgumentNullException(nameof(tickets));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
    }

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> IsBusy => State.Value(this, () => false);
    public IState<bool> HasVisibleTickets => State.Value(this, () => false);
    public IState<bool> CanManageStations => State.Value(this, () => _auth.HasPermission(PosPermission.KitchenManage));
    public IState<string> SelectedStationId => State.Value(this, () => "all");
    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<KitchenStationChoice>> StationChoices => State.Value(this, () => (IImmutableList<KitchenStationChoice>)ImmutableList.Create(new KitchenStationChoice("all", "Tất cả quầy")));

    [Value]
    public IState<IImmutableList<KitchenStation>> Stations => State.Value(this, () => (IImmutableList<KitchenStation>)ImmutableList<KitchenStation>.Empty);

    [Value]
    public IState<IImmutableList<KitchenTicketCardRow>> VisibleTickets => State.Value(this, () => (IImmutableList<KitchenTicketCardRow>)ImmutableList<KitchenTicketCardRow>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => ReloadAsync(ct);

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await CanManageStations.SetAsync(_auth.HasPermission(PosPermission.KitchenManage), ct);
            _rawStations = await _tickets.StationsAsync(includeArchived: true);
            _rawTickets = await _tickets.RecentTicketsAsync(500);
            _progress.Clear();
            foreach (var ticket in _rawTickets)
            {
                foreach (var p in await _tickets.ProgressAsync(ticket.Id))
                    _progress[Key(ticket.Id, p.LineId)] = p.Status;
            }
            await PublishProjectionAsync(ct);
        }
        catch (Exception)
        {
            await ErrorMessage.UpdateAsync(_ => "Không tải được phiếu. Bấm Làm mới để thử lại; lịch sử không bị thay đổi.", ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask SelectStationAsync(string stationId, CancellationToken ct = default)
    {
        _stationId = string.IsNullOrWhiteSpace(stationId) ? "all" : stationId;
        await SelectedStationId.UpdateAsync(_ => _stationId, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask AdvanceLineAsync(string ticketId, string lineId, PreparationLineStatus next, CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct)) return;
        await IsBusy.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var actorId = _auth.User?.Id ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn.");
            await _tickets.SetLineProgressAsync(ticketId, lineId, next, actorId, _auth.WorkSession?.Id);
            await ReloadAsync(ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask ResendTicketAsync(string ticketId, CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct)) return;
        var ticket = _rawTickets.FirstOrDefault(t => t.Id == ticketId);
        if (ticket is null) return;

        await IsBusy.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var actorId = _auth.User?.Id ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn.");
            await _tickets.SaveTicketAsync(ticket.ReprintCopy(actorId, _auth.WorkSession?.Id));
            await StatusMessage.UpdateAsync(_ => "Đã gửi lại phiếu · IN LẠI.", ct);
            await ReloadAsync(ct);
        }
        catch (Exception)
        {
            await ErrorMessage.UpdateAsync(_ => "Chưa gửi lại được. Phiếu gốc vẫn giữ nguyên; hãy thử lại.", ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask SaveStationAsync(string stationId, string name, string categoriesCsv, bool isDefault, CancellationToken ct = default)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var categoryList = categoriesCsv
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToArray();

            KitchenStation station;
            if (string.IsNullOrWhiteSpace(stationId))
            {
                station = KitchenStation.Create(name, categoryList, isDefault);
            }
            else
            {
                var existing = _rawStations.FirstOrDefault(s => s.Id == stationId)
                    ?? throw new InvalidOperationException("Không tìm thấy quầy.");
                station = existing with
                {
                    Name = KitchenStation.NormalizeName(name),
                    CategoryNames = KitchenStation.NormalizeCategories(categoryList),
                    IsDefault = isDefault
                };
            }

            await _tickets.SaveStationAsync(station);
            await ReloadAsync(ct);
            await StatusMessage.UpdateAsync(_ => $"Đã lưu quầy {station.Name}.", ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask ArchiveStationAsync(string stationId, CancellationToken ct = default)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await _tickets.ArchiveStationAsync(stationId);
            await ReloadAsync(ct);
            await StatusMessage.UpdateAsync(_ => "Đã lưu trữ quầy.", ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async ValueTask PublishProjectionAsync(CancellationToken ct)
    {
        var choices = new[] { new KitchenStationChoice("all", "Tất cả quầy") }
            .Concat(_rawStations.Select(s => new KitchenStationChoice(s.Id, s.Name)))
            .ToImmutableList();

        var visible = _rawTickets
            .Where(t => _stationId == "all" || t.StationId == _stationId || t.Kind == KitchenTicketKind.Routing)
            .Select(t =>
            {
                var lines = t.Lines.Select(line =>
                {
                    var current = _progress.GetValueOrDefault(Key(t.Id, line.Id), line.Status);
                    var next = t.Kind is KitchenTicketKind.Cancel or KitchenTicketKind.Reprint or KitchenTicketKind.Routing
                        ? null
                        : NextStatus(current);
                    return new KitchenTicketLineRow(
                        t.Id,
                        line.Id,
                        line.Quantity,
                        line.ProductName,
                        string.Join(" · ", line.Options),
                        line.Note,
                        current,
                        StatusLabel(current),
                        next.HasValue,
                        next.HasValue ? ActionLabel(next.Value) : string.Empty,
                        next ?? current);
                }).ToImmutableList();

                return new KitchenTicketCardRow(
                    t.Id,
                    t.OrderCode,
                    t.ServiceLabel,
                    t.StationName,
                    t.SentAt.ToString("HH:mm dd/MM"),
                    t.ActorId,
                    KindLabel(t.Kind),
                    t.SafeError,
                    t.Kind == KitchenTicketKind.Routing && !string.IsNullOrWhiteSpace(t.SafeError),
                    lines,
                    t);
            })
            .ToImmutableList();

        await StationChoices.UpdateAsync(_ => choices, ct);
        await Stations.UpdateAsync(_ => _rawStations.Where(s => !s.IsArchived).ToImmutableList(), ct);
        await VisibleTickets.UpdateAsync(_ => visible, ct);
        await HasVisibleTickets.SetAsync(visible.Count > 0, ct);
    }

    private static string Key(string ticketId, string lineId) => ticketId + ":" + lineId;

    private static PreparationLineStatus? NextStatus(PreparationLineStatus status) => status switch
    {
        PreparationLineStatus.Sent => PreparationLineStatus.InProgress,
        PreparationLineStatus.InProgress => PreparationLineStatus.Ready,
        PreparationLineStatus.Ready => PreparationLineStatus.Served,
        _ => null
    };

    private static string ActionLabel(PreparationLineStatus status) => status switch
    {
        PreparationLineStatus.InProgress => "Bắt đầu làm",
        PreparationLineStatus.Ready => "Xong món",
        _ => "Đã phục vụ"
    };

    private static string KindLabel(KitchenTicketKind kind) => kind switch
    {
        KitchenTicketKind.New => "MỚI",
        KitchenTicketKind.Add => "BỔ SUNG",
        KitchenTicketKind.Cancel => "HỦY MÓN",
        KitchenTicketKind.Routing => "CHUYỂN / GỘP / TÁCH BILL",
        _ => "IN LẠI"
    };

    private static string StatusLabel(PreparationLineStatus status) => status switch
    {
        PreparationLineStatus.New => "Mới",
        PreparationLineStatus.Sent => "Đã gửi",
        PreparationLineStatus.InProgress => "Đang làm",
        PreparationLineStatus.Ready => "Sẵn sàng",
        PreparationLineStatus.Served => "Đã phục vụ",
        _ => "Đã hủy"
    };
}
