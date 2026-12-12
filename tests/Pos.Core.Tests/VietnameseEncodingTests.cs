using System.Text;
using Pos.Core;

namespace Pos.Core.Tests;

/// <summary>
/// Orders printed "Cà Phê S?a Đá" on a real printer because CP1258 has no cell for a
/// precomposed two-mark letter. These tests keep that defect from coming back.
/// </summary>
public class VietnameseEncodingTests
{
    private static Encoding Cp1258()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1258);
    }

    // "ữ" (Sữa), "ắ" (tắt), "ể" (để) - two-mark letters, exactly where CP1258 breaks.
    [Theory]
    [InlineData("Cà Phê Sữa Đá")]
    [InlineData("Tóm tắt đơn")]
    [InlineData("Bánh mì để lâu")]
    [InlineData("Trà Đào Cam Sả")]
    public void Double_diacritics_survive_cp1258(string text)
    {
        var cp = Cp1258();

        // Precomposed loses the letter...
        var naive = cp.GetString(cp.GetBytes(text));
        // ...splitting the marks first keeps it (compared after recombining to NFC).
        var normalized = cp.GetString(cp.GetBytes(EscPos.Normalize(text, cp)))
                           .Normalize(NormalizationForm.FormC);

        Assert.Equal(text, normalized);
        Assert.DoesNotContain('?', normalized);

        // Only to prove this is a real defect, not a redundant test.
        if (text.Contains('ữ') || text.Contains('ắ') || text.Contains('ể'))
            Assert.Contains('?', naive);
    }

    [Fact]
    public void Other_encodings_are_left_alone()
    {
        const string text = "Cà Phê Sữa Đá";
        Assert.Equal(text, EscPos.Normalize(text, Encoding.UTF8));
    }

    [Fact]
    public void A_printed_receipt_carries_no_question_marks()
    {
        var cp = Cp1258();
        var cart = new Cart();
        cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
        cart.Add(new Product("Trà Đào Cam Sả", 45_000m, "Cà phê"));
        var order = Order.From(cart, "ORD-1", DateTimeOffset.Now, PaymentMethod.Cash, 100_000m);

        var bytes = EscPos.Build(order, "Beans & Bills", cp);
        var back = cp.GetString(bytes);

        Assert.DoesNotContain('?', back);
    }
}
