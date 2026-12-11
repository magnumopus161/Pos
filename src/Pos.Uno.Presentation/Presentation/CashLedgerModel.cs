using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record CashMovementRow(
    string Id,
    string CreatedAtText,
    string TypeLabel,
    string Category,
    string Reason,
    string OrderCodeSuffix,
    string ActorName,
    string ApprovedByLabel,
    string SignedDelta,
    bool IsNegativeDelta,
    bool IsPositiveDelta,
    bool CanReverse,
    CashMovement Movement);

[ReactiveBindable]
public sealed partial class CashLedgerModel
{
    private readonly ICashLedgerService _ledger;
    private readonly IPosSession _auth;

    private DateOnly _from = DateOnly.FromDateTime(DateTime.Today);
    private DateOnly _through = DateOnly.FromDateTime(DateTime.Today);
    private CashMovementType _type = CashMovementType.PaidIn;
    private string _amountText = string.Empty;
    private string _category = string.Empty;
    private string _reason = string.Empty;
    private string _managerUsername = string.Empty;
    private string _managerPassword = string.Empty;
    private string _reversingId = string.Empty;
    private string _reversalReason = string.Empty;
    private IReadOnlyList<CashMovement> _rawRows = [];

    public CashLedgerModel(ICashLedgerService ledger, IPosSession auth)
    {
        _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
    }

    public IState<string> OpeningCashFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> CashSalesNetFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> PaidInOutNetFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> ExpectedCashFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> HeaderSubtitle => State.Value(this, () => string.Empty);

    public IState<DateTimeOffset> FromDate => State.Value(this, () => new DateTimeOffset(_from.ToDateTime(TimeOnly.MinValue)));
    public IState<DateTimeOffset> ThroughDate => State.Value(this, () => new DateTimeOffset(_through.ToDateTime(TimeOnly.MinValue)));

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> IsSaving => State.Value(this, () => false);
    public IState<bool> HasRows => State.Value(this, () => false);
    public IState<bool> CanCreateMovement => State.Value(this, () => _auth.HasPermission(PosPermission.CashLedgerCreate));
    public IState<bool> IsPaidInSelected => State.Value(this, () => true);
    public IState<bool> NeedsManagerApproval => State.Value(this, () => false);

    public IState<string> AmountText => State.Value(this, () => string.Empty);
    public IState<string> Category => State.Value(this, () => string.Empty);
    public IState<string> Reason => State.Value(this, () => string.Empty);
    public IState<string> ManagerUsername => State.Value(this, () => string.Empty);
    public IState<string> ManagerPassword => State.Value(this, () => string.Empty);
    public IState<string> ReversalReason => State.Value(this, () => string.Empty);
    public IState<string> ReversingSummary => State.Value(this, () => string.Empty);

    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);
    public IState<string> EditorError => State.Value(this, () => string.Empty);
    public IState<string> ReversalError => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<CashMovementRow>> Rows => State.Value(this, () => (IImmutableList<CashMovementRow>)ImmutableList<CashMovementRow>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
        => await LoadAsync(ct);

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            await CanCreateMovement.SetAsync(_auth.HasPermission(PosPermission.CashLedgerCreate), ct);
            var current = await _ledger.CurrentSessionAsync(ct);
            var summary = CashLedgerCalculator.Summarize(current);
            _rawRows = await _ledger.SearchAsync(_from, _through, cancellationToken: ct);

            await OpeningCashFormatted.UpdateAsync(_ => Money.Format(summary.OpeningCash), ct);
            await CashSalesNetFormatted.UpdateAsync(_ => Money.Format(summary.CashSales - summary.Change), ct);
            await PaidInOutNetFormatted.UpdateAsync(_ => Money.Format(summary.PaidIn - summary.PaidOut), ct);
            await ExpectedCashFormatted.UpdateAsync(_ => Money.Format(summary.ExpectedCash), ct);
            await HeaderSubtitle.UpdateAsync(_ => $"{_rawRows.Count} bút toán · hoàn tiền trong ca hiện tại {Money.Format(summary.CashRefunds)}", ct);

            var projected = _rawRows.Select(row => new CashMovementRow(
                row.Id,
                row.CreatedAt.ToString("HH:mm:ss · dd/MM"),
                TypeLabel(row.Type),
                row.Category,
                row.Reason,
                string.IsNullOrWhiteSpace(row.OrderCode) ? string.Empty : $" · {row.OrderCode}",
                row.ActorName,
                string.IsNullOrWhiteSpace(row.ApprovedByName) ? string.Empty : $"Duyệt: {row.ApprovedByName}",
                Signed(row.ExpectedCashDelta),
                row.ExpectedCashDelta < 0m,
                row.ExpectedCashDelta > 0m,
                CanReverse(row),
                row)).ToImmutableList();

            await HasRows.SetAsync(projected.Count > 0, ct);
            await Rows.UpdateAsync(_ => projected, ct);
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

    public async ValueTask SetDateRangeAsync(DateTimeOffset from, DateTimeOffset through, CancellationToken ct = default)
    {
        var fromDate = DateOnly.FromDateTime(from.Date);
        var throughDate = DateOnly.FromDateTime(through.Date);
        if (throughDate < fromDate)
            throughDate = fromDate;

        _from = fromDate;
        _through = throughDate;
        await FromDate.SetAsync(new DateTimeOffset(_from.ToDateTime(TimeOnly.MinValue)), ct);
        await ThroughDate.SetAsync(new DateTimeOffset(_through.ToDateTime(TimeOnly.MinValue)), ct);
        await LoadAsync(ct);
    }

    public async ValueTask SetMovementTypePaidInAsync(bool isPaidIn, CancellationToken ct = default)
    {
        _type = isPaidIn ? CashMovementType.PaidIn : CashMovementType.PaidOut;
        await IsPaidInSelected.SetAsync(isPaidIn, ct);
    }

    public async ValueTask UpdateMovementDraftAsync(
        string amountText,
        string category,
        string reason,
        string managerUsername,
        string managerPassword,
        CancellationToken ct = default)
    {
        _amountText = amountText;
        _category = category;
        _reason = reason;
        _managerUsername = managerUsername;
        _managerPassword = managerPassword;

        await AmountText.UpdateAsync(_ => _amountText, ct);
        await Category.UpdateAsync(_ => _category, ct);
        await Reason.UpdateAsync(_ => _reason, ct);
        await ManagerUsername.UpdateAsync(_ => _managerUsername, ct);
        await ManagerPassword.UpdateAsync(_ => _managerPassword, ct);
        await NeedsManagerApproval.SetAsync(ComputeNeedsApproval(), ct);
    }

    public async ValueTask ResetMovementDraftAsync(CancellationToken ct = default)
    {
        _type = CashMovementType.PaidIn;
        _amountText = string.Empty;
        _category = string.Empty;
        _reason = string.Empty;
        _managerUsername = string.Empty;
        _managerPassword = string.Empty;
        await IsPaidInSelected.SetAsync(true, ct);
        await AmountText.UpdateAsync(_ => string.Empty, ct);
        await Category.UpdateAsync(_ => string.Empty, ct);
        await Reason.UpdateAsync(_ => string.Empty, ct);
        await ManagerUsername.UpdateAsync(_ => string.Empty, ct);
        await ManagerPassword.UpdateAsync(_ => string.Empty, ct);
        await NeedsManagerApproval.SetAsync(false, ct);
        await EditorError.UpdateAsync(_ => string.Empty, ct);
    }

    public async ValueTask SaveMovementAsync(CancellationToken ct = default)
    {
        if (await IsSaving.Value(ct)) return;
        await IsSaving.SetAsync(true, ct);
        await EditorError.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);

        try
        {
            var amount = ParseAmount(_amountText);
            await _ledger.RecordAsync(_type, amount, _category, _reason, _managerUsername, _managerPassword, null, ct);
            await StatusMessage.UpdateAsync(_ => "Đã ghi movement vào sổ quỹ.", ct);
            await ResetMovementDraftAsync(ct);
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            await EditorError.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsSaving.SetAsync(false, ct);
        }
    }

    public async ValueTask BeginReverseAsync(string movementId, CancellationToken ct = default)
    {
        _reversingId = movementId;
        _reversalReason = string.Empty;
        var row = _rawRows.FirstOrDefault(r => r.Id == movementId);
        var summary = row is null
            ? string.Empty
            : $"{TypeLabel(row.Type)} · {Money.Format(row.Amount)} · {row.Category}";
        await ReversingSummary.UpdateAsync(_ => summary, ct);
        await ReversalReason.UpdateAsync(_ => string.Empty, ct);
        await ReversalError.UpdateAsync(_ => string.Empty, ct);
    }

    public async ValueTask UpdateReversalReasonAsync(string reason, CancellationToken ct = default)
    {
        _reversalReason = reason;
        await ReversalReason.UpdateAsync(_ => _reversalReason, ct);
    }

    public async ValueTask ReverseAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_reversingId)) return;
        await IsSaving.SetAsync(true, ct);
        await ReversalError.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);

        try
        {
            await _ledger.ReverseAsync(_reversingId, _reversalReason, null, null, ct);
            _reversingId = string.Empty;
            await StatusMessage.UpdateAsync(_ => "Đã tạo bút toán đảo.", ct);
            await LoadAsync(ct);
        }
        catch (Exception ex)
        {
            await ReversalError.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsSaving.SetAsync(false, ct);
        }
    }

    public string BuildCsvContent()
    {
        var lines = new List<string> { "Thời gian,Loại,Số tiền,Tác động két,Loại thu chi,Lý do,Người tạo,Ca,Đơn hàng" };
        lines.AddRange(_rawRows.Select(x => string.Join(',',
            Csv(x.CreatedAt.ToString("O")),
            Csv(TypeLabel(x.Type)),
            x.Amount.ToString("0.##", CultureInfo.InvariantCulture),
            x.ExpectedCashDelta.ToString("0.##", CultureInfo.InvariantCulture),
            Csv(x.Category),
            Csv(x.Reason),
            Csv(x.ActorName),
            Csv(x.WorkSessionId),
            Csv(x.OrderCode))));
        return "\uFEFF" + string.Join("\r\n", lines);
    }

    private static decimal ParseAmount(string text)
        => decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0m;

    private bool ComputeNeedsApproval()
        => ParseAmount(_amountText) >= CashLedgerService.ManagerApprovalThreshold && !_auth.HasPermission(PosPermission.CashLedgerReverse);

    private bool CanReverse(CashMovement row)
        => _auth.HasPermission(PosPermission.CashLedgerReverse)
           && row.Type is CashMovementType.PaidIn or CashMovementType.PaidOut
           && !_rawRows.Any(x => x.ReversesMovementId == row.Id);

    private static string Signed(decimal value)
        => (value >= 0 ? "+" : "−") + Money.Format(Math.Abs(value));

    private static string TypeLabel(CashMovementType type) => type switch
    {
        CashMovementType.OpeningCash => "Đầu ca",
        CashMovementType.CashSale => "Bán tiền mặt",
        CashMovementType.Change => "Tiền thừa",
        CashMovementType.PaidIn => "Thu vào",
        CashMovementType.PaidOut => "Chi ra",
        CashMovementType.CashRefund => "Hoàn tiền",
        CashMovementType.CustomerDeposit => "Thu cọc",
        CashMovementType.CustomerDepositRefund => "Hoàn cọc",
        CashMovementType.ClosingCount => "Kiểm đếm cuối ca",
        _ => "Đảo bút toán"
    };

    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}
