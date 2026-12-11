using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record DiningChoiceItem(string Id, string Label);

public sealed partial record DiningAreaRow(
    string Id,
    string Name,
    int SortOrder,
    bool IsArchived,
    string StatusLabel,
    DiningArea Area);

public sealed partial record DiningTableRow(
    string Id,
    string AreaId,
    string AreaName,
    string Name,
    int Seats,
    DiningTableStatus Status,
    string StatusLabel,
    int SortOrder,
    bool IsArchived,
    string? CurrentOrderCode,
    DateTimeOffset? UpdatedAt,
    DiningTable Table);

[ReactiveBindable]
public sealed partial class DiningManagementModel
{
    public const int TablePageSize = 12;

    private readonly IDiningTableStore _diningTables;

    private IReadOnlyList<DiningArea> _rawAreas = [];
    private IReadOnlyList<DiningTable> _rawTables = [];
    private string _tableSearch = string.Empty;
    private string _areaFilter = "all";
    private string _statusFilter = "all";
    private int _page = 1;

    public DiningManagementModel(IDiningTableStore diningTables)
    {
        _diningTables = diningTables ?? throw new ArgumentNullException(nameof(diningTables));
    }

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> HasAreas => State.Value(this, () => false);
    public IState<bool> HasActiveAreas => State.Value(this, () => false);
    public IState<bool> HasTables => State.Value(this, () => false);
    public IState<bool> HasFilteredTables => State.Value(this, () => false);
    public IState<bool> HasFilters => State.Value(this, () => false);
    public IState<int> FilteredTableCount => State.Value(this, () => 0);
    public IState<int> CurrentPage => State.Value(this, () => 1);
    public IState<int> TotalPages => State.Value(this, () => 1);
    public IState<bool> CanGoPrevious => State.Value(this, () => false);
    public IState<bool> CanGoNext => State.Value(this, () => false);

    public IState<string> TableSearch => State.Value(this, () => string.Empty);
    public IState<string> AreaFilter => State.Value(this, () => "all");
    public IState<string> StatusFilter => State.Value(this, () => "all");

    public IState<string> NewAreaName => State.Value(this, () => string.Empty);
    public IState<string> NewTableName => State.Value(this, () => string.Empty);
    public IState<string> NewTableAreaId => State.Value(this, () => string.Empty);

    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<DiningChoiceItem>> AreaChoices => State.Value(this, () => (IImmutableList<DiningChoiceItem>)ImmutableList<DiningChoiceItem>.Empty);

    [Value]
    public IState<IImmutableList<DiningChoiceItem>> AreaFilterChoices => State.Value(this, () => (IImmutableList<DiningChoiceItem>)ImmutableList.Create(new DiningChoiceItem("all", "Tất cả khu vực")));

    [Value]
    public IState<IImmutableList<DiningAreaRow>> Areas => State.Value(this, () => (IImmutableList<DiningAreaRow>)ImmutableList<DiningAreaRow>.Empty);

    [Value]
    public IState<IImmutableList<DiningTableRow>> PagedTables => State.Value(this, () => (IImmutableList<DiningTableRow>)ImmutableList<DiningTableRow>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => LoadAsync(ct);

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            _rawAreas = await _diningTables.AreasAsync(includeArchived: true);
            _rawTables = await _diningTables.TablesAsync(includeArchived: true);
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

    public async ValueTask AddAreaAsync(string name, CancellationToken ct = default)
    {
        await RunActionAsync(async () =>
        {
            var area = DiningArea.Create(name, _rawAreas.Count * 10 + 10);
            await _diningTables.SaveAreaAsync(area);
            await NewAreaName.UpdateAsync(_ => string.Empty, ct);
            return $"Đã thêm khu vực {area.Name}.";
        }, ct);
    }

    public ValueTask SaveAreaAsync(string id, string name, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            var existing = _rawAreas.FirstOrDefault(a => a.Id == id)
                ?? throw new InvalidOperationException("Không tìm thấy khu vực.");
            await _diningTables.SaveAreaAsync(new DiningArea(existing.Id, DiningArea.NormalizeName(name), existing.SortOrder, existing.IsArchived));
            return "Đã lưu thay đổi khu vực.";
        }, ct);

    public ValueTask ArchiveAreaAsync(string id, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _diningTables.ArchiveAreaAsync(id);
            return "Đã lưu trữ khu vực.";
        }, ct);

    public ValueTask RestoreAreaAsync(string id, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _diningTables.RestoreAreaAsync(id);
            return "Đã khôi phục khu vực.";
        }, ct);

    public ValueTask DeleteAreaAsync(string id, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _diningTables.DeleteAreaAsync(id);
            return "Đã xóa khu vực.";
        }, ct);

    public async ValueTask AddTableAsync(string areaId, string name, string seatsText, CancellationToken ct = default)
    {
        await RunActionAsync(async () =>
        {
            var seats = int.TryParse(seatsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            var table = DiningTable.Create(areaId, name, seats: seats, sortOrder: _rawTables.Count * 10 + 10);
            await _diningTables.SaveTableAsync(table);
            await NewTableName.UpdateAsync(_ => string.Empty, ct);
            return $"Đã thêm bàn {table.Name}.";
        }, ct);
    }

    public ValueTask SaveTableAsync(
        string id,
        string areaId,
        string name,
        string seatsText,
        DiningTableStatus status,
        CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            var existing = _rawTables.FirstOrDefault(t => t.Id == id)
                ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            var seats = int.TryParse(seatsText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : existing.Seats;
            await _diningTables.SaveTableAsync(new DiningTable(
                existing.Id,
                areaId,
                DiningTable.NormalizeName(name),
                status,
                seats,
                existing.SortOrder,
                existing.IsArchived,
                existing.CurrentOrderCode,
                existing.UpdatedAt));
            return "Đã lưu thay đổi bàn.";
        }, ct);

    public ValueTask ArchiveTableAsync(string id, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _diningTables.ArchiveTableAsync(id);
            return "Đã lưu trữ bàn.";
        }, ct);

    public ValueTask RestoreTableAsync(string id, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _diningTables.RestoreTableAsync(id);
            return "Đã khôi phục bàn.";
        }, ct);

    public ValueTask DeleteTableAsync(string id, CancellationToken ct = default)
        => RunActionAsync(async () =>
        {
            await _diningTables.DeleteTableAsync(id);
            return "Đã xóa bàn.";
        }, ct);

    public async ValueTask SetTableSearchAsync(string query, CancellationToken ct = default)
    {
        _tableSearch = query;
        _page = 1;
        await TableSearch.UpdateAsync(_ => _tableSearch, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask SetAreaFilterAsync(string areaId, CancellationToken ct = default)
    {
        _areaFilter = string.IsNullOrWhiteSpace(areaId) ? "all" : areaId;
        _page = 1;
        await AreaFilter.UpdateAsync(_ => _areaFilter, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask SetStatusFilterAsync(string status, CancellationToken ct = default)
    {
        _statusFilter = string.IsNullOrWhiteSpace(status) ? "all" : status;
        _page = 1;
        await StatusFilter.UpdateAsync(_ => _statusFilter, ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask ClearTableFiltersAsync(CancellationToken ct = default)
    {
        _tableSearch = string.Empty;
        _areaFilter = "all";
        _statusFilter = "all";
        _page = 1;
        await TableSearch.UpdateAsync(_ => string.Empty, ct);
        await AreaFilter.UpdateAsync(_ => "all", ct);
        await StatusFilter.UpdateAsync(_ => "all", ct);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask PreviousPageAsync(CancellationToken ct = default)
    {
        _page = Math.Max(1, _page - 1);
        await PublishProjectionAsync(ct);
    }

    public async ValueTask NextPageAsync(CancellationToken ct = default)
    {
        _page++;
        await PublishProjectionAsync(ct);
    }

    private async ValueTask RunActionAsync(Func<Task<string>> action, CancellationToken ct)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var message = await action();
            await LoadAsync(ct);
            await StatusMessage.UpdateAsync(_ => message, ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
            await LoadAsync(ct);
        }
    }

    private async ValueTask PublishProjectionAsync(CancellationToken ct)
    {
        var activeAreas = _rawAreas.Where(a => !a.IsArchived).OrderBy(a => a.SortOrder).ToList();
        var areaChoices = activeAreas.Select(a => new DiningChoiceItem(a.Id, a.Name)).ToImmutableList();
        var areaFilterChoices = new[] { new DiningChoiceItem("all", "Tất cả khu vực") }.Concat(areaChoices).ToImmutableList();

        var currentNewArea = await NewTableAreaId.Value(ct) ?? string.Empty;
        if (activeAreas.All(a => a.Id != currentNewArea))
            await NewTableAreaId.UpdateAsync(_ => activeAreas.FirstOrDefault()?.Id ?? string.Empty, ct);

        var areaRows = _rawAreas
            .OrderBy(a => a.IsArchived)
            .ThenBy(a => a.SortOrder)
            .Select(a => new DiningAreaRow(a.Id, a.Name, a.SortOrder, a.IsArchived, a.IsArchived ? "Đã lưu trữ" : "Đang dùng", a))
            .ToImmutableList();

        var filteredTables = _rawTables.Where(MatchesTable).OrderBy(t => t.IsArchived).ThenBy(t => t.SortOrder).ToList();
        var totalPages = Math.Max(1, (int)Math.Ceiling(filteredTables.Count / (double)TablePageSize));
        _page = Math.Clamp(_page, 1, totalPages);

        var pagedTables = filteredTables
            .Skip((_page - 1) * TablePageSize)
            .Take(TablePageSize)
            .Select(t =>
            {
                var areaName = _rawAreas.FirstOrDefault(a => a.Id == t.AreaId)?.Name ?? "Khu vực";
                return new DiningTableRow(t.Id, t.AreaId, areaName, t.Name, t.Seats, t.Status, StatusLabel(t.Status, t.IsArchived), t.SortOrder, t.IsArchived, t.CurrentOrderCode, t.UpdatedAt, t);
            })
            .ToImmutableList();

        var hasFilters = !string.IsNullOrWhiteSpace(_tableSearch) || _areaFilter != "all" || _statusFilter != "all";

        await AreaChoices.UpdateAsync(_ => areaChoices, ct);
        await AreaFilterChoices.UpdateAsync(_ => areaFilterChoices, ct);
        await Areas.UpdateAsync(_ => areaRows, ct);
        await PagedTables.UpdateAsync(_ => pagedTables, ct);

        await HasAreas.SetAsync(areaRows.Count > 0, ct);
        await HasActiveAreas.SetAsync(areaChoices.Count > 0, ct);
        await HasTables.SetAsync(_rawTables.Count > 0, ct);
        await HasFilteredTables.SetAsync(filteredTables.Count > 0, ct);
        await HasFilters.SetAsync(hasFilters, ct);
        await FilteredTableCount.SetAsync(filteredTables.Count, ct);
        await CurrentPage.SetAsync(_page, ct);
        await TotalPages.SetAsync(totalPages, ct);
        await CanGoPrevious.SetAsync(_page > 1, ct);
        await CanGoNext.SetAsync(_page < totalPages, ct);
    }

    private bool MatchesTable(DiningTable t)
    {
        var q = _tableSearch.Trim();
        var matchesSearch = q.Length == 0 || t.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        var matchesArea = _areaFilter == "all" || t.AreaId == _areaFilter;
        var matchesStatus = _statusFilter == "all" || (_statusFilter == "archived" ? t.IsArchived : !t.IsArchived && t.Status.ToString() == _statusFilter);
        return matchesSearch && matchesArea && matchesStatus;
    }

    private static string StatusLabel(DiningTableStatus status, bool archived) => archived
        ? "Đã lưu trữ"
        : status switch
        {
            DiningTableStatus.Available => "Trống",
            DiningTableStatus.Occupied => "Đang phục vụ",
            DiningTableStatus.AwaitingPayment => "Chờ thanh toán",
            DiningTableStatus.NeedsCleaning => "Cần dọn",
            _ => "Ngưng dùng"
        };
}
