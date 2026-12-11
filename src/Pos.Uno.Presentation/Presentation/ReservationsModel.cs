using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record ReservationChoiceItem(string Id, string Label);

public sealed partial record ReservationRowItem(
    string Id,
    ReservationKind Kind,
    string KindLabel,
    string CustomerName,
    string MaskedPhone,
    int PartySize,
    string TimeRangeText,
    string SourceLabel,
    string StatusLabel,
    ReservationStatus Status,
    string TableDisplay,
    string Note,
    decimal DepositBalance,
    string DepositBalanceFormatted,
    bool HasDeposit,
    bool CanConfirm,
    bool CanMarkArrived,
    bool CanCheckIn,
    bool CanComplete,
    bool CanCancel,
    bool CanNoShow,
    ReservationListItem Item);

[ReactiveBindable]
public sealed partial class ReservationsModel
{
    private readonly IReservationService _service;
    private readonly IDiningTableStore _diningTables;
    private readonly IOrderStore _orders;
    private readonly ICustomerStore _customers;
    private readonly CartMvuxBridge _cartBridge;
    private readonly IPosSession _auth;
    private readonly NavigationCoordinator? _navigation;

    private DateOnly _date = DateOnly.FromDateTime(DateTime.Now);
    private string _search = string.Empty;
    private IReadOnlyList<DiningArea> _rawAreas = [];
    private IReadOnlyList<DiningTable> _rawTables = [];
    private IReadOnlyList<ReservationListItem> _rawItems = [];

    public ReservationsModel(
        IReservationService service,
        IDiningTableStore diningTables,
        IOrderStore orders,
        ICustomerStore customers,
        CartMvuxBridge cartBridge,
        IPosSession auth,
        NavigationCoordinator? navigation = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _diningTables = diningTables ?? throw new ArgumentNullException(nameof(diningTables));
        _orders = orders ?? throw new ArgumentNullException(nameof(orders));
        _customers = customers ?? throw new ArgumentNullException(nameof(customers));
        _cartBridge = cartBridge ?? throw new ArgumentNullException(nameof(cartBridge));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _navigation = navigation;
    }

    public IState<DateTimeOffset> SelectedDate => State.Value(this, () => new DateTimeOffset(_date.ToDateTime(TimeOnly.MinValue)));
    public IState<string> DateLabel => State.Value(this, () => _date.ToString("dd/MM/yyyy"));
    public IState<string> SearchQuery => State.Value(this, () => string.Empty);

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> HasItems => State.Value(this, () => false);
    public IState<bool> CanManage => State.Value(this, () => _auth.HasPermission(PosPermission.ReservationsManage));
    public IState<bool> CanManageDeposits => State.Value(this, () => _auth.HasPermission(PosPermission.ReservationsDeposits));
    public IState<bool> CanOverrideConflict => State.Value(this, () => _auth.HasPermission(PosPermission.ReservationsOverride));

    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<ReservationRowItem>> Items => State.Value(this, () => (IImmutableList<ReservationRowItem>)ImmutableList<ReservationRowItem>.Empty);

    [Value]
    public IState<IImmutableList<ReservationChoiceItem>> AreaChoices => State.Value(this, () => (IImmutableList<ReservationChoiceItem>)ImmutableList<ReservationChoiceItem>.Empty);

    [Value]
    public IState<IImmutableList<ReservationChoiceItem>> AvailableTableChoices => State.Value(this, () => (IImmutableList<ReservationChoiceItem>)ImmutableList<ReservationChoiceItem>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        _rawAreas = await _diningTables.AreasAsync();
        _rawTables = await _diningTables.TablesAsync();
        await LoadAsync(ct);
    }

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await CanManage.SetAsync(_auth.HasPermission(PosPermission.ReservationsManage), ct);
            await CanManageDeposits.SetAsync(_auth.HasPermission(PosPermission.ReservationsDeposits), ct);
            await CanOverrideConflict.SetAsync(_auth.HasPermission(PosPermission.ReservationsOverride), ct);

            _rawAreas = await _diningTables.AreasAsync();
            _rawTables = await _diningTables.TablesAsync();
            _rawItems = await _service.TimelineAsync(_date, _search, ct);
            await PublishProjectionAsync(ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask ShiftDateAsync(int days, CancellationToken ct = default)
    {
        _date = _date.AddDays(days);
        await LoadAsync(ct);
    }

    public async ValueTask SelectDateAsync(DateTimeOffset date, CancellationToken ct = default)
    {
        _date = DateOnly.FromDateTime(date.Date);
        await LoadAsync(ct);
    }

    public async ValueTask SetSearchQueryAsync(string query, CancellationToken ct = default)
    {
        _search = query;
        await SearchQuery.UpdateAsync(_ => _search, ct);
        await LoadAsync(ct);
    }

    public IReadOnlyList<DiningArea> GetAreas() => _rawAreas;
    public IReadOnlyList<DiningTable> GetTables() => _rawTables;

    public Task<Reservation?> FindByIdAsync(string id, CancellationToken ct = default)
        => _service.FindAsync(id, ct);

    public Task<IReadOnlyList<DepositLedgerEntry>> GetDepositsAsync(string reservationId, CancellationToken ct = default)
        => _service.DepositsAsync(reservationId, ct);

    public Task<IReadOnlyList<ReservationAuditEvent>> GetAuditAsync(string reservationId, CancellationToken ct = default)
        => _service.AuditAsync(reservationId, ct);

    public async ValueTask<string> SaveReservationAsync(
        string editingId,
        ReservationKind kind,
        DateOnly date,
        string startTimeText,
        string endTimeText,
        string partySizeText,
        string customerName,
        string phone,
        ReservationSource source,
        string areaId,
        string tableId,
        string note,
        bool overrideConflict,
        string overrideReason,
        CancellationToken ct = default)
    {
        var cleanName = customerName.Trim();
        if (cleanName.Length is < 1 or > 120)
            return "Tên khách phải từ 1 đến 120 ký tự.";
        if (CustomerPrivacy.NormalizePhone(phone).Length < 8)
            return "Số điện thoại khách hàng không hợp lệ.";
        if (!TimeOnly.TryParse(startTimeText, out var start))
            return "Giờ bắt đầu phải đúng định dạng HH:mm.";
        if (!TimeOnly.TryParse(endTimeText, out var end))
            return "Giờ kết thúc phải đúng định dạng HH:mm.";
        if (start > end)
            return "Giờ bắt đầu phải nhỏ hơn hoặc bằng giờ kết thúc.";
        if (!int.TryParse(partySizeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var partySize) || partySize is < 1 or > 100)
            return "Số khách phải từ 1 đến 100.";

        try
        {
            var startLocal = date.ToDateTime(start);
            var endLocal = date.ToDateTime(end);
            var startsAt = new DateTimeOffset(startLocal, TimeZoneInfo.Local.GetUtcOffset(startLocal));
            var endsAt = new DateTimeOffset(endLocal, TimeZoneInfo.Local.GetUtcOffset(endLocal));
            var area = _rawAreas.FirstOrDefault(a => a.Id == areaId);
            var table = _rawTables.FirstOrDefault(t => t.Id == tableId);
            var existing = string.IsNullOrWhiteSpace(editingId) ? null : await _service.FindAsync(editingId, ct);

            var model = existing is null
                ? Reservation.Create(kind, startsAt, endsAt, partySize, cleanName, phone, source, note, area?.Id, area?.Name, table?.Id, table?.Name)
                : Reservation.Normalize(existing with
                {
                    Kind = kind,
                    StartsAt = startsAt,
                    EndsAt = endsAt,
                    PartySize = partySize,
                    CustomerName = cleanName,
                    Phone = phone,
                    Source = source,
                    Note = note,
                    AreaId = area?.Id,
                    AreaName = area?.Name,
                    TableId = table?.Id,
                    TableName = table?.Name
                });

            await _service.SaveAsync(new ReservationSaveCommand(model, overrideConflict, overrideReason), ct);
            await StatusMessage.UpdateAsync(_ => "Đã lưu booking.", ct);
            await LoadAsync(ct);
            return string.Empty;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public async ValueTask TransitionStatusAsync(string reservationId, ReservationStatus status, string reason, CancellationToken ct = default)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await _service.TransitionAsync(new ReservationTransitionCommand(reservationId, status, reason), ct);
            await StatusMessage.UpdateAsync(_ => $"Đã chuyển trạng thái thành {StatusLabel(status)}.", ct);
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask<string> CheckInToTableAsync(string reservationId, string tableId, CancellationToken ct = default)
    {
        try
        {
            var cart = _cartBridge.Cart;
            if (!cart.IsEmpty || cart.DiningTable is not null || cart.Reservation is not null)
                return "Hãy lưu hoặc thanh toán bill hiện tại trước khi check-in booking khác.";

            var table = _rawTables.FirstOrDefault(t => t.Id == tableId)
                ?? throw new InvalidOperationException("Vui lòng chọn bàn trống.");
            var area = _rawAreas.First(a => a.Id == table.AreaId);
            var code = await _orders.NextCodeAsync();
            var updated = await _service.TransitionAsync(new ReservationTransitionCommand(
                reservationId,
                ReservationStatus.Seated,
                TableId: table.Id,
                TableName: table.Name,
                AreaId: area.Id,
                AreaName: area.Name,
                OrderCode: code), ct);

            cart.Clear();
            cart.AssignOrderCode(code);
            cart.AttachDiningTable(new DiningTableSnapshot(table.Id, table.Name, area.Id, area.Name));
            cart.AttachReservation(new ReservationSnapshot(
                updated.Id,
                updated.CustomerName,
                updated.MaskedPhone,
                table.Id,
                table.Name,
                area.Id,
                area.Name,
                await _service.DepositBalanceAsync(updated.Id, ct)));

            if (!string.IsNullOrWhiteSpace(updated.CustomerId) && await _customers.FindByIdAsync(updated.CustomerId) is { } customer)
                cart.AttachCustomer(customer.ToSnapshot());

            _cartBridge.NotifyChanged();
            if (_navigation is not null)
                await _navigation.ResolveAndNavigateAsync("/");

            return string.Empty;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    public async ValueTask<string> RecordDepositAsync(
        string reservationId,
        DepositEntryType type,
        string amountText,
        DepositTenderMethod method,
        string reference,
        string reason,
        CancellationToken ct = default)
    {
        try
        {
            if (!decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
                return "Số tiền cọc không hợp lệ.";
            if (method != DepositTenderMethod.Cash && string.IsNullOrWhiteSpace(reference))
                return "Tham chiếu là bắt buộc với thanh toán điện tử.";

            var key = $"deposit:{type}:{reservationId}:{Guid.NewGuid():N}";
            var cmd = new DepositCommand(reservationId, amount, method, key, reference, reason);
            if (type == DepositEntryType.Received)
                await _service.ReceiveDepositAsync(cmd, ct);
            else if (type == DepositEntryType.Refunded)
                await _service.RefundDepositAsync(cmd, ct);
            else
                await _service.ForfeitDepositAsync(cmd, ct);

            await StatusMessage.UpdateAsync(_ => "Đã ghi bút toán tiền cọc.", ct);
            await LoadAsync(ct);
            return string.Empty;
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private async ValueTask PublishProjectionAsync(CancellationToken ct)
    {
        await SelectedDate.SetAsync(new DateTimeOffset(_date.ToDateTime(TimeOnly.MinValue)), ct);
        await DateLabel.UpdateAsync(_ => _date.ToString("dd/MM/yyyy"), ct);

        var areaChoices = _rawAreas
            .Select(a => new ReservationChoiceItem(a.Id, a.Name))
            .ToImmutableList();
        await AreaChoices.UpdateAsync(_ => areaChoices, ct);

        var availableTables = _rawTables
            .Where(t => !t.IsArchived && t.Status == DiningTableStatus.Available)
            .Select(t => new ReservationChoiceItem(t.Id, $"{AreaName(t.AreaId)} · {t.Name} ({t.Seats} ghế)"))
            .ToImmutableList();
        await AvailableTableChoices.UpdateAsync(_ => availableTables, ct);

        var manage = _auth.HasPermission(PosPermission.ReservationsManage);
        var projected = _rawItems.Select(r => new ReservationRowItem(
            r.Id,
            r.Kind,
            r.Kind == ReservationKind.Waitlist ? "Waitlist" : "Booking",
            r.CustomerName,
            r.MaskedPhone,
            r.PartySize,
            $"{r.StartsAt.LocalDateTime:HH:mm}–{r.EndsAt.LocalDateTime:HH:mm}",
            SourceLabel(r.Source),
            StatusLabel(r.Status),
            r.Status,
            string.IsNullOrWhiteSpace(r.TableName)
                ? (string.IsNullOrWhiteSpace(r.AreaName) ? "Chưa xếp bàn" : r.AreaName)
                : $"{r.AreaName} · {r.TableName}".Trim(' ', '·'),
            r.Note,
            r.DepositBalance,
            Money.Format(r.DepositBalance),
            r.DepositBalance > 0m,
            manage && r.Status == ReservationStatus.Booked,
            manage && r.Status is ReservationStatus.Booked or ReservationStatus.Confirmed,
            manage && r.Status is ReservationStatus.Arrived or ReservationStatus.Waiting,
            manage && r.Status == ReservationStatus.Seated,
            manage && r.Status is ReservationStatus.Booked or ReservationStatus.Confirmed or ReservationStatus.Arrived or ReservationStatus.Waiting,
            manage && r.Status is ReservationStatus.Booked or ReservationStatus.Confirmed or ReservationStatus.Arrived,
            r)).ToImmutableList();

        await HasItems.SetAsync(projected.Count > 0, ct);
        await Items.UpdateAsync(_ => projected, ct);
    }

    private string AreaName(string areaId)
        => _rawAreas.FirstOrDefault(a => a.Id == areaId)?.Name ?? "Khu vực";

    private static string SourceLabel(ReservationSource source) => source switch
    {
        ReservationSource.Phone => "Điện thoại",
        ReservationSource.WalkIn => "Walk-in",
        ReservationSource.Social => "Mạng xã hội",
        ReservationSource.Website => "Website",
        _ => "Khác"
    };

    private static string StatusLabel(ReservationStatus status) => status switch
    {
        ReservationStatus.Booked => "Đã đặt",
        ReservationStatus.Confirmed => "Đã xác nhận",
        ReservationStatus.Arrived => "Đã đến",
        ReservationStatus.Waiting => "Đang chờ",
        ReservationStatus.Seated => "Đã xếp bàn",
        ReservationStatus.Completed => "Hoàn tất",
        ReservationStatus.Cancelled => "Đã hủy",
        _ => "No-show"
    };
}
