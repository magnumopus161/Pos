using Pos.Core;

namespace Pos.App.Components.Pages;

public partial class LanClientSales
{
    private LanBillSummary? _checkoutBill;
    private decimal _checkoutTotal;
    private string _checkoutCashText = "0", _checkoutTenderedText = "0", _checkoutReference = "";
    private bool _checkoutConfirmed;
    private string? _checkoutCashError, _checkoutTenderedError, _checkoutReferenceError, _checkoutConfirmationError, _checkoutFormError;
    private static bool TryCheckoutMoney(string text, out decimal value) =>
        decimal.TryParse(text, out value) && value >= 0 && value <= 1_000_000_000m && decimal.Truncate(value) == value;
    private decimal CheckoutCardPreview => TryCheckoutMoney(_checkoutCashText, out var cash) && cash <= _checkoutTotal ? _checkoutTotal - cash : 0;

    private void BeginCheckout(LanBillSummary bill)
    {
        if (BusyForNewIntent || bill.State != OpenBillState.PaymentInProgress) return;
        _checkoutBill = bill;
        _checkoutTotal = EstimatedTotal(bill.Id);
        _checkoutCashText = "0"; _checkoutTenderedText = "0"; _checkoutReference = "";
        _checkoutConfirmed = false;
        _checkoutCashError = _checkoutTenderedError = _checkoutReferenceError = _checkoutConfirmationError = _checkoutFormError = null;
    }

    private async Task SubmitCheckoutAsync()
    {
        if (BusyForNewIntent || _checkoutBill is not { } bill) return;
        _checkoutCashError = _checkoutTenderedError = _checkoutReferenceError = _checkoutConfirmationError = _checkoutFormError = null;
        if (!TryCheckoutMoney(_checkoutCashText, out var cash) || cash >= _checkoutTotal)
            _checkoutCashError = "Phần tiền mặt phải là số nguyên từ 0 và nhỏ hơn tổng máy chủ. Thu hoàn toàn tiền mặt bằng nút Thu tiền mặt.";
        if (!TryCheckoutMoney(_checkoutTenderedText, out var tendered) || tendered < cash || cash == 0 && tendered != 0)
            _checkoutTenderedError = "Tiền mặt khách đưa phải đủ phần tiền mặt; bằng 0 khi chỉ dùng EDC.";
        var reference = _checkoutReference.Trim();
        if (reference.Length == 0 || reference.Length > LanCheckoutTenderResolver.MaximumReferenceLength || reference.Any(char.IsControl))
            _checkoutReferenceError = "Nhập mã tham chiếu EDC hợp lệ, tối đa 128 ký tự.";
        if (!_checkoutConfirmed) _checkoutConfirmationError = "Xác nhận EDC đã thành công trước khi ghi nhận.";
        if (_checkoutCashError is not null || _checkoutTenderedError is not null || _checkoutReferenceError is not null || _checkoutConfirmationError is not null) return;
        if (CheckoutIntentStore is not { } store)
        {
            BlockForSupportRecovery("Không có lưu trữ khôi phục EDC/chia tiền. Chưa gửi lệnh; liên hệ hỗ trợ.");
            _checkoutFormError = _error;
            return;
        }
        var intent = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill.Id, bill.Revision,
            new(cash, tendered, _checkoutTotal - cash, reference), ConfirmedIndependentEdc: true);
        _submitting = true;
        try
        {
            try { await store.SavePendingCheckoutIntentAsync(intent, _lifetime.Token); }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                BlockForSupportRecovery("Không lưu được yêu cầu EDC/chia tiền. Chưa gửi lệnh; không quẹt lại EDC, liên hệ hỗ trợ.");
                _checkoutFormError = _error;
                return;
            }
            _pendingCheckout = intent;
            var result = await Lan.PayCheckoutAsync(intent, _lifetime.Token);
            if (result is { Outcome: LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed } && result.BillId == intent.BillId)
                await AcceptCheckoutResultAsync(intent, result);
            else if (result?.Outcome is LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.Invalid or LanCashPaymentOutcome.Missing or LanCashPaymentOutcome.ChangedIntent)
            {
                // EDC succeeded externally. A rejected POS command never permits charging again.
                BlockForSupportRecovery("Máy chủ từ chối ghi nhận EDC/chia tiền. Giữ yêu cầu và chứng từ EDC; dừng thu tiền, liên hệ hỗ trợ để đối soát.");
                _checkoutFormError = _error;
            }
            else await ResolveCheckoutReceiptAsync(intent);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            if (_pendingCheckout is not null)
            {
                try { await ResolveCheckoutReceiptAsync(intent); }
                catch (Exception) { _error = "Chưa xác nhận thanh toán EDC/chia tiền. Giữ yêu cầu cũ; không quẹt thẻ hay thu tiền lại."; }
            }
        }
        finally { _submitting = false; }
    }

    private async Task ResolveCheckoutReceiptAsync(LanCheckoutPaymentCommand intent)
    {
        var receipt = await Lan.FindCommittedCheckoutPaymentAsync(intent, _lifetime.Token);
        if (receipt is { Outcome: LanCashPaymentOutcome.Replayed } && receipt.BillId == intent.BillId)
            await AcceptCheckoutResultAsync(intent, receipt);
        else _error = "Máy chủ chưa xác nhận thanh toán EDC/chia tiền. Giữ yêu cầu cũ; không quẹt thẻ hay thu tiền lại.";
    }

    private async Task AcceptCheckoutResultAsync(LanCheckoutPaymentCommand intent, LanCashPaymentResult receipt)
    {
        if (CheckoutIntentStore is not { } store)
        {
            BlockForSupportRecovery("Không có lưu trữ khôi phục EDC/chia tiền. Liên hệ hỗ trợ.");
            return;
        }
        await store.ClearPendingCheckoutIntentAsync(intent.CommandId, _lifetime.Token);
        if ((await store.LoadPendingCheckoutIntentAsync(_lifetime.Token)).Status != LanCheckoutPaymentIntentLoadStatus.None)
        {
            BlockForSupportRecovery("Chưa xóa được trạng thái EDC/chia tiền sau đối soát. Dừng thao tác và liên hệ hỗ trợ.");
            return;
        }
        _pendingCheckout = null;
        _checkoutBill = null;
        _lastPayment = receipt;
        _lastCheckoutTender = intent.Tender;
        await ReloadAsync();
    }

    private LanCheckoutTender? _lastCheckoutTender;
}
