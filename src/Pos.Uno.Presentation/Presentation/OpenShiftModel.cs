using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record ShiftChoiceItem(
    WorkShiftTemplate Template,
    string Id,
    string Label,
    string Hours,
    DateOnly BusinessDate,
    bool IsSelected);

[ReactiveBindable]
public sealed partial class OpenShiftModel
{
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;
    private readonly NavigationCoordinator _navigation;
    private readonly TimeProvider _clock;
    private IReadOnlyList<ShiftChoiceItem> _loadedChoices = [];

    public OpenShiftModel(
        IPosSession auth,
        ISettingsStore settings,
        NavigationCoordinator navigation,
        TimeProvider? clock = null)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
        _clock = clock ?? TimeProvider.System;
    }

    [Value]
    public IState<IImmutableList<ShiftChoiceItem>> Shifts => State.Value(this, () => (IImmutableList<ShiftChoiceItem>)ImmutableList<ShiftChoiceItem>.Empty);
    public IState<string?> SelectedTemplateId => State.Value(this, () => (string?)null);
    public IState<string> OpeningCashText => State.Value(this, () => "0");
    public IState<string?> ShiftSelectionMessage => State.Value(this, () => (string?)null);
    public IState<string?> ShiftError => State.Value(this, () => (string?)null);
    public IState<string?> OpeningCashError => State.Value(this, () => (string?)null);
    public IState<string?> FormError => State.Value(this, () => (string?)null);
    public IState<bool> IsBusy => State.Value(this, () => false);
    public IState<string> OperatorSummary => State.Value(this, () =>
        _auth.User is null ? string.Empty : $"{_auth.User.DisplayName} · {_auth.User.RoleName}");

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var now = _clock.GetLocalNow();
        var templates = WorkShiftScheduler.Validate(await _settings.GetWorkShiftTemplatesAsync());
        var fallbackDate = DateOnly.FromDateTime(now.LocalDateTime);

        var active = templates
            .Where(t => t.IsActive)
            .OrderBy(t => t.SortOrder)
            .ThenBy(t => t.Name, StringComparer.Ordinal)
            .Select(t => new ShiftChoiceItem(
                t,
                t.Id,
                t.Name,
                $"{t.StartsAt:HH:mm} – {t.EndsAt:HH:mm}",
                t.BusinessDateFor(now.LocalDateTime),
                false))
            .ToList();

        var selection = WorkShiftScheduler.SelectCurrent(templates, now);
        string? selectedId = null;
        string selectionMessage;
        if (selection.Template is not null)
        {
            selectedId = selection.Template.Id;
            selectionMessage = $"Đã tự chọn {selection.Template.Name} theo giờ hiện tại {now:HH:mm}.";
            if (selection.BusinessDate != fallbackDate)
            {
                selectionMessage += " Ca này qua ngày mới; ngày kinh doanh được tính là ngày bắt đầu ca.";
            }
        }
        else
        {
            selectionMessage = active.Count == 0
                ? "Không có ca làm việc đang hoạt động. Vui lòng liên hệ quản trị viên."
                : selection.Warning + " Vui lòng chọn ca thủ công.";
        }

        _loadedChoices = active.Select(c => c with { IsSelected = c.Id == selectedId }).ToList();
        await SelectedTemplateId.SetAsync(selectedId, ct);
        await ShiftSelectionMessage.SetAsync(selectionMessage, ct);
        await Shifts.UpdateAsync(_ => _loadedChoices.ToImmutableList(), ct);
        await ShiftError.SetAsync(null, ct);
        await OpeningCashError.SetAsync(null, ct);
        await FormError.SetAsync(null, ct);
        await OperatorSummary.SetAsync(
            _auth.User is null ? string.Empty : $"{_auth.User.DisplayName} · {_auth.User.RoleName}", ct);
    }

    public async ValueTask SelectShiftAsync(string templateId, CancellationToken ct = default)
    {
        var picked = _loadedChoices.FirstOrDefault(x => x.Id == templateId);
        if (picked is null) return;

        _loadedChoices = _loadedChoices.Select(x => x with { IsSelected = x.Id == templateId }).ToList();
        await SelectedTemplateId.SetAsync(templateId, ct);
        await Shifts.UpdateAsync(_ => _loadedChoices.ToImmutableList(), ct);
        await ShiftSelectionMessage.SetAsync($"Chọn thủ công {picked.Label}.", ct);
        await ShiftError.SetAsync(null, ct);
    }

    public async ValueTask AddPresetCashAsync(long delta, CancellationToken ct = default)
    {
        var currentText = (await OpeningCashText.Value(ct)) ?? "0";
        var digits = NormalizeDigits(currentText);
        var current = long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        var next = current > AuthSession.MaxOpeningCash - delta ? AuthSession.MaxOpeningCash : current + delta;
        await OpeningCashText.SetAsync(next.ToString(CultureInfo.InvariantCulture), ct);
        await OpeningCashError.SetAsync(null, ct);
    }

    public async ValueTask ResetCashAsync(CancellationToken ct = default)
    {
        await OpeningCashText.SetAsync("0", ct);
        await OpeningCashError.SetAsync(null, ct);
    }

    public async ValueTask OpenShiftAsync(CancellationToken ct = default)
    {
        if (await IsBusy.Value(ct)) return;

        var selectedId = await SelectedTemplateId.Value(ct);
        var selected = _loadedChoices.FirstOrDefault(x => x.Id == selectedId);
        var shiftError = selected is null ? "Vui lòng chọn ca làm việc." : null;

        var rawCash = (await OpeningCashText.Value(ct)) ?? string.Empty;
        var (cashValid, amount, cashError) = ValidateOpeningCash(rawCash);

        await ShiftError.SetAsync(shiftError, ct);
        await OpeningCashError.SetAsync(cashValid ? null : cashError, ct);
        await FormError.SetAsync(null, ct);

        if (shiftError is not null || !cashValid || selected is null) return;

        await OpeningCashText.SetAsync(amount.ToString(CultureInfo.InvariantCulture), ct);
        await IsBusy.SetAsync(true, ct);
        try
        {
            var result = await _auth.OpenShiftAsync(selected.Template, amount, selected.BusinessDate);
            if (!result.Success)
            {
                await FormError.SetAsync(result.Error ?? "Không thể mở ca. Vui lòng thử lại.", ct);
                return;
            }

            await _navigation.ResolveAndNavigateAsync();
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public ValueTask LogoutAsync(CancellationToken ct = default)
    {
        _navigation.Logout();
        return ValueTask.CompletedTask;
    }

    public static (bool Success, long Amount, string? Error) ValidateOpeningCash(string value)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            return (false, 0, "Vui lòng nhập tiền mặt đầu ca bằng số nguyên VND.");
        if (trimmed.StartsWith("-", StringComparison.Ordinal))
            return (false, 0, "Tiền mặt đầu ca không được nhỏ hơn 0 ₫.");
        if (trimmed.Any(c => c is < '0' or > '9'))
            return (false, 0, "Tiền mặt đầu ca phải là số nguyên VND chỉ gồm chữ số.");
        if (!long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
            return (false, 0, "Tiền mặt đầu ca phải là số nguyên VND hợp lệ.");
        if (amount > AuthSession.MaxOpeningCash)
            return (false, 0, $"Tiền mặt đầu ca không được vượt quá {Money.Format(AuthSession.MaxOpeningCash)}.");
        return (true, amount, null);
    }

    private static string NormalizeDigits(string value)
    {
        var digits = new string(value.Where(c => c is >= '0' and <= '9').ToArray());
        return digits.Length == 0 ? "0" : digits.Length <= 13 ? digits : digits[..13];
    }
}
