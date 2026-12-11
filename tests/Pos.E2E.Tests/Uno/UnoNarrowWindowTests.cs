using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Narrow-terminal pass: a 1024x640 window is the realistic floor for a POS terminal or a split screen.
/// The shell, the tender choices and the dense back-office forms must stay operable there.
/// </summary>
[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoNarrowWindowTests
{
    [Test]
    public async Task NarrowWindow_CheckoutAndDenseFormsStayOperable()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        // Baseline at the default window size.
        await app.Ui.AddSeededProductToCartAsync();

        await app.ResizeWindowAsync(1024, 640);

        // The cart keeps its line and the tender choices stay reachable.
        await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
        await app.Ui.ClickByTextAsync("Thanh toán", exactMatch: true);
        await app.Ui.WaitForTextAsync("Phương thức thanh toán");
        await app.Ui.WaitForTextAsync("Tiền mặt");
        await app.Ui.WaitForTextAsync("Xác nhận thanh toán");

        // Switching tender must remain possible at this width.
        await app.Ui.ClickByTextAsync("Thẻ", exactMatch: true);
        await app.Ui.WaitForTextAsync("Mã duyệt / tham chiếu");
        await app.Ui.ClickByTextAsync("Tiền mặt", exactMatch: true);
        await app.Ui.WaitForTextAsync("Nhập đủ tiền khách đưa.");
        await app.Ui.ReturnToSalesFromCheckoutAsync();

        // Dense back-office forms must still render their controls.
        await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
        Assert.That(app.Ui.GetEdits().Count, Is.GreaterThan(0), "VAT settings must expose editable fields at 1024x640.");
        await app.Ui.ClickByTextAsync("Lưu VAT", exactMatch: true);

        await app.Ui.NavigateAndAssertAsync("Khách hàng", "Thêm khách");
        await app.Ui.WaitForTextAsync("Hạng thành viên");

        // Restoring the default size must not break the shell either.
        await app.ResizeWindowAsync(1500, 900);
        await app.Ui.WaitForTextAsync("Thêm khách");
    }
}
