using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record CloseShiftOrderLineRow(
    string OrderCode,
    string PaidAtText,
    string PaymentLabel,
    string TotalFormatted,
    string SafeReference);

[ReactiveBindable]
public sealed partial class CloseShiftModel
{
    private readonly ICloseShiftService _closeShifts;
    private readonly IDataProtectionService? _protection;
    private readonly NavigationCoordinator? _navigation;

    private CloseShiftDraft? _draft;
    private string _actualCashText = "0";
    private string _note = string.Empty;
    private bool _shiftClosed;

    public CloseShiftModel(
        ICloseShiftService closeShifts,
        IDataProtectionService? protection = null,
        NavigationCoordinator? navigation = null)
    {
        _closeShifts = closeShifts ?? throw new ArgumentNullException(nameof(closeShifts));
        _protection = protection;
        _navigation = navigation;
    }

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> IsClosing => State.Value(this, () => false);
    public IState<bool> IsShiftClosed => State.Value(this, () => false);
    public IState<bool> HasDraft => State.Value(this, () => false);
    public IState<bool> CanClose => State.Value(this, () => false);

    public IState<string> CashierName => State.Value(this, () => string.Empty);
    public IState<string> BusinessDateText => State.Value(this, () => string.Empty);
    public IState<string> ShiftDisplayName => State.Value(this, () => string.Empty);
    public IState<string> OpeningCashFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> PaidOrderCountText => State.Value(this, () => "0");
    public IState<string> NetRevenueFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> CashPaymentFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> SystemCashFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> QrPaymentFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> CardPaymentFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> OtherPaymentFormatted => State.Value(this, () => Money.Format(0));
    public IState<string> TransactionsSummary => State.Value(this, () => string.Empty);

    public IState<string> ActualCashText => State.Value(this, () => "0");
    public IState<string> ActualCashError => State.Value(this, () => string.Empty);
    public IState<string> DifferenceLabel => State.Value(this, () => "Khớp tiền");
    public IState<string> DifferenceFormatted => State.Value(this, () => Money.Format(0));
    public IState<bool> IsDifferenceZero => State.Value(this, () => true);
    public IState<bool> NeedsNote => State.Value(this, () => false);
    public IState<string> Note => State.Value(this, () => string.Empty);
    public IState<string> NoteError => State.Value(this, () => string.Empty);

    public IState<string> LoadError => State.Value(this, () => string.Empty);
    public IState<string> CloseError => State.Value(this, () => string.Empty);
    public IState<string> BackupWarning => State.Value(this, () => string.Empty);
    public IState<string> ExportStatusMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<CloseShiftOrderLineRow>> Lines => State.Value(this, () => (IImmutableList<CloseShiftOrderLineRow>)ImmutableList<CloseShiftOrderLineRow>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => ReloadAsync(ct);

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await LoadError.UpdateAsync(_ => string.Empty, ct);
        await CloseError.UpdateAsync(_ => string.Empty, ct);

        try
        {
            _draft = await _closeShifts.DraftCurrentAsync(ct);
            _actualCashText = _draft.SystemCash.ToString(CultureInfo.InvariantCulture);
            await ActualCashText.UpdateAsync(_ => _actualCashText, ct);

            await HasDraft.SetAsync(true, ct);
            await CashierName.UpdateAsync(_ => _draft.Session.DisplayName, ct);
            await BusinessDateText.UpdateAsync(_ => _draft.Session.BusinessDate.ToString("dd/MM/yyyy"), ct);
            await ShiftDisplayName.UpdateAsync(_ => _draft.Session.ShiftDisplayName, ct);
            await OpeningCashFormatted.UpdateAsync(_ => Money.Format(_draft.Session.OpeningCash), ct);
            await PaidOrderCountText.UpdateAsync(_ => _draft.PaidOrderCount.ToString(CultureInfo.InvariantCulture), ct);
            await NetRevenueFormatted.UpdateAsync(_ => Money.Format(_draft.NetRevenue), ct);
            await CashPaymentFormatted.UpdateAsync(_ => Money.Format(_draft.PaymentTotals.Cash), ct);
            await SystemCashFormatted.UpdateAsync(_ => Money.Format(_draft.SystemCash), ct);
            await QrPaymentFormatted.UpdateAsync(_ => Money.Format(_draft.PaymentTotals.QrTransfer), ct);
            await CardPaymentFormatted.UpdateAsync(_ => Money.Format(_draft.PaymentTotals.Card), ct);
            await OtherPaymentFormatted.UpdateAsync(_ => Money.Format(_draft.PaymentTotals.Other), ct);
            await TransactionsSummary.UpdateAsync(
                _ => $"{_draft.PaidOrderCount} đơn thanh toán · {_draft.CancelledOrderCount} đơn hủy · {_draft.RefundedOrderCount} hoàn tiền",
                ct);

            var rows = _draft.Lines.Select(line => new CloseShiftOrderLineRow(
                line.OrderCode,
                line.PaidAt.ToString("HH:mm"),
                PaymentLabel(line.Method),
                Money.Format(line.Total),
                string.IsNullOrWhiteSpace(line.SafeReference) ? "—" : line.SafeReference)).ToImmutableList();
            await Lines.UpdateAsync(_ => rows, ct);

            await RecomputeValidationAsync(ct);
        }
        catch (Exception ex)
        {
            _draft = null;
            await HasDraft.SetAsync(false, ct);
            await LoadError.UpdateAsync(_ => ex.Message, ct);
            await RecomputeValidationAsync(ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask UpdateActualCashTextAsync(string text, CancellationToken ct = default)
    {
        if (string.Equals(_actualCashText, text, StringComparison.Ordinal)) return;
        _actualCashText = text;
        await ActualCashText.UpdateAsync(_ => _actualCashText, ct);
        await RecomputeValidationAsync(ct);
    }

    public async ValueTask UpdateNoteAsync(string note, CancellationToken ct = default)
    {
        if (string.Equals(_note, note, StringComparison.Ordinal)) return;
        _note = note;
        await Note.UpdateAsync(_ => _note, ct);
        await RecomputeValidationAsync(ct);
    }

    public async ValueTask CloseShiftAsync(CancellationToken ct = default)
    {
        await RecomputeValidationAsync(ct);
        if (_draft is null || !(await CanClose.Value(ct))) return;

        await IsClosing.SetAsync(true, ct);
        await CanClose.SetAsync(false, ct);
        await CloseError.UpdateAsync(_ => string.Empty, ct);
        await BackupWarning.UpdateAsync(_ => string.Empty, ct);

        try
        {
            var actualCash = ParseActualCash(_actualCashText);
            var result = await _closeShifts.CloseCurrentAsync(actualCash, _note, _draft.CalculatedAt, ct);
            if (result.Success)
            {
                _shiftClosed = true;
                await IsShiftClosed.SetAsync(true, ct);
                if (_protection is not null)
                {
                    try
                    {
                        await _protection.CreateCloseShiftBackupIfConfiguredAsync(ct);
                    }
                    catch (Exception ex)
                    {
                        // The shift is already closed authoritatively; a failed backup must not trap the
                        // operator on a closed shift. Surface the warning and continue to the next shift.
                        await BackupWarning.UpdateAsync(_ => $"Ca đã kết thành công nhưng backup sau kết ca thất bại: {ex.Message}", ct);
                    }
                }

                if (_navigation is not null)
                    await _navigation.ResolveAndNavigateAsync("/open-shift");
            }
            else
            {
                await CloseError.UpdateAsync(_ => result.Error ?? "Không thể kết ca.", ct);
            }
        }
        catch (Exception ex)
        {
            await CloseError.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsClosing.SetAsync(false, ct);
            await RecomputeValidationAsync(ct);
        }
    }

    public string BuildDraftCsvContent()
    {
        if (_draft is null) return string.Empty;
        var actualCash = ParseActualCash(_actualCashText);
        var difference = _draft.Difference(Math.Max(0, actualCash));
        var rows = new List<string>
        {
            "BÁO CÁO KẾT CA (NHÁP)",
            $"Thu ngân,{Csv(_draft.Session.DisplayName)}",
            $"Ngày,{_draft.Session.BusinessDate:dd/MM/yyyy}",
            $"Ca,{Csv(_draft.Session.ShiftDisplayName)}",
            $"Mở ca,{_draft.Session.OpenedAt:dd/MM/yyyy HH:mm}",
            $"Tiền đầu ca,{_draft.Session.OpeningCash}",
            $"Tiền mặt hệ thống,{_draft.SystemCash}",
            $"Tiền mặt thực tế,{actualCash}",
            $"Chênh lệch,{difference}",
            $"Ghi chú,{Csv(_note)}",
            "",
            "Mã đơn,Thời gian,Phương thức,Tổng tiền,Tham chiếu"
        };
        rows.AddRange(_draft.Lines.Select(line => string.Join(",",
            Csv(line.OrderCode),
            Csv(line.PaidAt.ToString("dd/MM/yyyy HH:mm")),
            Csv(PaymentLabel(line.Method)),
            line.Total.ToString("0.##", CultureInfo.InvariantCulture),
            Csv(line.SafeReference))));
        return "\uFEFF" + string.Join("\r\n", rows);
    }

    private async ValueTask RecomputeValidationAsync(CancellationToken ct)
    {
        var actual = ParseActualCash(_actualCashText);
        var actualError = actual < 0 || actual > CloseShiftService.MaxActualCash
            ? "Tiền mặt thực tế phải là số nguyên VND từ 0 đến 999.999.999.999."
            : string.Empty;

        var difference = _draft is null || !string.IsNullOrEmpty(actualError) ? 0L : actual - _draft.SystemCash;
        var needsNote = difference != 0L;
        var noteError = needsNote && string.IsNullOrWhiteSpace(_note)
            ? "Vui lòng nhập lý do chênh lệch tiền mặt."
            : string.Empty;

        var closing = await IsClosing.Value(ct);
        var canClose = !closing && !_shiftClosed && _draft is not null && string.IsNullOrEmpty(actualError) && string.IsNullOrEmpty(noteError);

        await ActualCashError.UpdateAsync(_ => actualError, ct);
        await NeedsNote.SetAsync(needsNote, ct);
        await NoteError.UpdateAsync(_ => noteError, ct);
        await IsDifferenceZero.SetAsync(difference == 0L, ct);
        await DifferenceLabel.UpdateAsync(_ => difference == 0L ? "Khớp tiền" : difference < 0L ? "Thiếu" : "Thừa", ct);
        await DifferenceFormatted.UpdateAsync(_ => Money.Format(Math.Abs(difference)), ct);
        await CanClose.SetAsync(canClose, ct);
    }

    private static long ParseActualCash(string text)
        => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : -1L;

    private static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Tiền mặt",
        PaymentMethod.Card => "Thẻ",
        PaymentMethod.QrTransfer => "Chuyển khoản/QR",
        PaymentMethod.DepositCredit => "Tiền cọc booking",
        PaymentMethod.ExternalOnline => "Thanh toán online",
        PaymentMethod.Combined => "Kết hợp",
        _ => "Khác"
    };

    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}
