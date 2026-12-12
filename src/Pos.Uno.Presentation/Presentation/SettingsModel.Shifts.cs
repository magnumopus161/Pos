using System.Collections.Immutable;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

// Each group keeps its own file; the model class itself is partial and the page binds all of them.
public sealed partial class SettingsModel
{
    public async ValueTask NewShiftAsync(CancellationToken ct = default)
    {
        _editingShiftId = null;
        await ShiftEditorCode.UpdateAsync(_ => string.Empty, ct);
        await ShiftEditorName.UpdateAsync(_ => string.Empty, ct);
        await ShiftEditorStart.UpdateAsync(_ => "08:00", ct);
        await ShiftEditorEnd.UpdateAsync(_ => "16:00", ct);
        await ShiftEditorActive.SetAsync(true, ct);
        await ShiftEditorBusinessDatePolicy.UpdateAsync(_ => nameof(WorkShiftBusinessDatePolicy.ShiftStartDate), ct);
        await ShiftEditorNote.UpdateAsync(_ => string.Empty, ct);
        await IsShiftEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask EditShiftAsync(SettingsShiftRow row, CancellationToken ct = default)
    {
        _editingShiftId = row.Id;
        await ShiftEditorCode.UpdateAsync(_ => row.Code, ct);
        await ShiftEditorName.UpdateAsync(_ => row.Name, ct);
        await ShiftEditorStart.UpdateAsync(_ => row.Start, ct);
        await ShiftEditorEnd.UpdateAsync(_ => row.End, ct);
        await ShiftEditorActive.SetAsync(row.Active, ct);
        await ShiftEditorBusinessDatePolicy.UpdateAsync(_ => row.BusinessDatePolicy, ct);
        await ShiftEditorNote.UpdateAsync(_ => row.Note, ct);
        await IsShiftEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseShiftEditorAsync(CancellationToken ct = default)
        => await IsShiftEditorOpen.SetAsync(false, ct);

    public async ValueTask SaveShiftEditorAsync(CancellationToken ct = default)
    {
        await ShiftError.SetAsync(false, ct);
        await ShiftMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var start = ParseShiftTime(await ShiftEditorStart ?? string.Empty);
            var end = ParseShiftTime(await ShiftEditorEnd ?? string.Empty);
            var code = await ShiftEditorCode ?? string.Empty;
            var name = await ShiftEditorName ?? string.Empty;
            var active = await ShiftEditorActive;
            var note = await ShiftEditorNote ?? string.Empty;
            var policyStr = await ShiftEditorBusinessDatePolicy ?? nameof(WorkShiftBusinessDatePolicy.ShiftStartDate);
            var policy = Enum.TryParse<WorkShiftBusinessDatePolicy>(policyStr, out var p) ? p : WorkShiftBusinessDatePolicy.ShiftStartDate;

            var list = _rawShiftRows.ToList();
            var idx = list.FindIndex(r => r.Id == _editingShiftId);
            var now = DateTimeOffset.Now;
            var legacyShift = start < new TimeOnly(14, 30) ? WorkShift.Morning : start < new TimeOnly(22, 30) ? WorkShift.Afternoon : WorkShift.Evening;

            var templates = list.Select(r => new WorkShiftTemplate(
                r.Id, r.Shift, r.Code, r.Name, ParseShiftTime(r.Start), ParseShiftTime(r.End), r.Active, r.SortOrder, r.Note,
                Enum.TryParse<WorkShiftBusinessDatePolicy>(r.BusinessDatePolicy, out var rp) ? rp : WorkShiftBusinessDatePolicy.ShiftStartDate,
                r.CreatedAt, r.UpdatedAt)).ToList();

            var editedTemplate = new WorkShiftTemplate(
                _editingShiftId ?? Guid.NewGuid().ToString("N"),
                legacyShift,
                code,
                name,
                start,
                end,
                active,
                idx >= 0 ? templates[idx].SortOrder : (templates.Count + 1) * 10,
                note,
                policy,
                idx >= 0 ? templates[idx].CreatedAt ?? now : now,
                now);

            if (idx >= 0) templates[idx] = editedTemplate;
            else templates.Add(editedTemplate);

            await _settings.SetWorkShiftTemplatesAsync(templates).ConfigureAwait(false);
            await ApplyShiftTemplatesToStateAsync(templates, ct);
            await IsShiftEditorOpen.SetAsync(false, ct);
            await ShiftMessage.UpdateAsync(_ => $"Đã lưu ca {name.Trim()}.", ct);
        }
        catch (Exception ex)
        {
            await ShiftError.SetAsync(true, ct);
            await ShiftMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask MoveShiftUpAsync(SettingsShiftRow row, CancellationToken ct = default)
        => await MoveShiftAsync(row.Id, -1, ct);

    public async ValueTask MoveShiftDownAsync(SettingsShiftRow row, CancellationToken ct = default)
        => await MoveShiftAsync(row.Id, 1, ct);

    private async Task MoveShiftAsync(string id, int direction, CancellationToken ct)
    {
        var idx = _rawShiftRows.FindIndex(r => r.Id == id);
        var target = idx + direction;
        if (idx < 0 || target < 0 || target >= _rawShiftRows.Count) return;

        var candidate = _rawShiftRows.ToList();
        (candidate[idx], candidate[target]) = (candidate[target], candidate[idx]);
        await PersistShiftListAsync(candidate, "Đã cập nhật thứ tự ca làm việc.", ct);
    }

    public async ValueTask RemoveShiftAsync(SettingsShiftRow row, CancellationToken ct = default)
    {
        var candidate = _rawShiftRows.Where(r => r.Id != row.Id).ToList();
        await PersistShiftListAsync(candidate, $"Đã xóa ca {row.Name}.", ct);
    }

    public async ValueTask ResetShiftDefaultsAsync(CancellationToken ct = default)
    {
        try
        {
            await _settings.SetWorkShiftTemplatesAsync(WorkShiftTemplate.Defaults).ConfigureAwait(false);
            await ApplyShiftTemplatesToStateAsync(WorkShiftTemplate.Defaults, ct);
            await ShiftError.SetAsync(false, ct);
            await ShiftMessage.UpdateAsync(_ => "Đã khôi phục cấu hình ca mặc định.", ct);
        }
        catch (Exception ex)
        {
            await ShiftError.SetAsync(true, ct);
            await ShiftMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task PersistShiftListAsync(List<SettingsShiftRow> list, string successMessage, CancellationToken ct)
    {
        try
        {
            var templates = list.Select((r, index) => new WorkShiftTemplate(
                string.IsNullOrWhiteSpace(r.Id) ? Guid.NewGuid().ToString("N") : r.Id,
                r.Shift, r.Code, r.Name, ParseShiftTime(r.Start), ParseShiftTime(r.End), r.Active, (index + 1) * 10,
                r.Note, Enum.TryParse<WorkShiftBusinessDatePolicy>(r.BusinessDatePolicy, out var rp) ? rp : WorkShiftBusinessDatePolicy.ShiftStartDate,
                r.CreatedAt, r.UpdatedAt)).ToList();

            await _settings.SetWorkShiftTemplatesAsync(templates).ConfigureAwait(false);
            await ApplyShiftTemplatesToStateAsync(templates, ct);
            await ShiftError.SetAsync(false, ct);
            await ShiftMessage.UpdateAsync(_ => successMessage, ct);
        }
        catch (Exception ex)
        {
            await ShiftError.SetAsync(true, ct);
            await ShiftMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task ApplyShiftTemplatesToStateAsync(IEnumerable<WorkShiftTemplate> templates, CancellationToken ct)
    {
        var ordered = templates.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToList();
        _rawShiftRows.Clear();
        for (var i = 0; i < ordered.Count; i++)
        {
            var x = ordered[i];
            _rawShiftRows.Add(new SettingsShiftRow(
                x.Id,
                x.Shift,
                x.Code,
                x.Name,
                x.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture),
                x.EndsAt.ToString("HH:mm", CultureInfo.InvariantCulture),
                x.IsActive,
                x.SortOrder,
                x.Note,
                x.BusinessDatePolicy.ToString(),
                x.CreatedAt,
                x.UpdatedAt,
                i > 0,
                i < ordered.Count - 1,
                x.IsActive ? "Hoạt động" : "Tắt",
                x.BusinessDatePolicy == WorkShiftBusinessDatePolicy.ShiftStartDate ? "Ngày bắt đầu ca" : "Theo ngày thực"));
        }
        await ShiftRows.UpdateAsync(_ => _rawShiftRows.ToImmutableList(), ct);
    }

    private static TimeOnly ParseShiftTime(string value)
    {
        if (!TimeOnly.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new InvalidOperationException("Giờ ca phải có định dạng HH:mm.");
        return new TimeOnly(time.Hour, time.Minute);
    }

    // Feature Toggles
}
