using System.Text;
using CsCheck;
using Pos.Core;

namespace Pos.Core.Tests;

/// <summary>
/// Property-based guards for the two places where "it fits" is easy to break by accident and hard to see in a single
/// example: every rendered receipt line has to fit the paper, and every encoding path has to stay printable.
/// CsCheck shrinks a counter-example to the shortest failing input, so a regression names the exact text.
/// </summary>
public class ReceiptLayoutPropertyTests
{
    static ReceiptLayoutPropertyTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static readonly Gen<string> ItemName =
        Gen.String[Gen.Char["a-zA-Z0-9 àáảãạăâđêôơư ÀÁẢÃẠĂÂĐÊÔƠƯ-"], 0, 40];

    private static Order BuildOrder(string name, int quantity, decimal unitPrice)
    {
        var cart = new Cart();
        var product = new Product(string.IsNullOrWhiteSpace(name) ? "Món" : name, unitPrice, "UAT");
        for (var i = 0; i < Math.Max(1, quantity); i++)
        {
            cart.Add(product);
        }

        return Order.From(cart, "#ORD-PROP", DateTimeOffset.UnixEpoch, PaymentMethod.Cash, unitPrice * 10m);
    }

    [Fact]
    public void Every_rendered_line_fits_the_paper_width()
    {
        Gen.Select(ItemName, Gen.Int[1, 9], Gen.Decimal[0m, 2_000_000m])
           .Sample((name, quantity, price) =>
           {
               var order = BuildOrder(name, quantity, price);

               foreach (var width in new[] { Receipt.Width58, Receipt.Width80 })
               {
                   var text = Receipt.Render(order, "Quán Cà Phê Sữa Đá", width);
                   foreach (var line in text.Split('\n'))
                   {
                       var trimmed = line.TrimEnd('\r');
                       Assert.True(trimmed.Length <= width,
                           $"line '{trimmed}' is {trimmed.Length} chars, wider than {width} ({name} x{quantity} @{price})");
                   }
               }
           }, iter: 400);
    }

    [Fact]
    public void Cp1258_output_is_always_re_encodable_and_keeps_ascii()
    {
        var encoding = Encoding.GetEncoding(1258);

        ItemName.Sample(name =>
        {
            var normalized = EscPos.Normalize(name, encoding);
            Assert.Equal(normalized, encoding.GetString(encoding.GetBytes(normalized)));

            // A precomposed letter becomes base + a combining tone mark, so the text never gets shorter and no
            // letter may be lost.
            Assert.True(normalized.Length >= name.Length, $"'{name}' shrank to '{normalized}'");
            foreach (var ascii in name.Where(c => c < 128))
            {
                Assert.Contains(ascii, normalized);
            }
        }, iter: 400);
    }

    [Fact]
    public void Accent_stripping_never_returns_a_non_ascii_char()
    {
        ItemName.Sample(name =>
        {
            var folded = EscPos.ToAscii(name);
            Assert.All(folded, c => Assert.True(c < 128, $"'{c}' from '{name}'"));
            // One character in, one character out: only the markings disappear.
            Assert.True(folded.Length <= name.Length, $"'{name}' grew to '{folded}'");
            foreach (var letter in name.Where(char.IsAsciiLetter))
            {
                Assert.Contains(letter, folded);
            }
        }, iter: 400);
    }

    [Fact]
    public void A_code_page_that_cannot_encode_the_text_falls_back_instead_of_printing_question_marks()
    {
        ItemName.Sample(name =>
        {
            var order = BuildOrder(name, 1, 25_000m);
            var ascii = Encoding.GetEncoding(437);
            var bytes = EscPos.Build(order, "Quán", ascii);
            var printed = ascii.GetString(bytes);

            Assert.DoesNotContain("??", printed);
            Assert.Contains(EscPos.SelectCodeTable(ascii), bytes);
        }, iter: 200);
    }

    [Fact]
    public void Select_code_table_emits_esc_t_only_for_known_tables()
    {
        Assert.Equal(new byte[] { 0x1B, (byte)'t', 54 }, EscPos.SelectCodeTable(Encoding.GetEncoding(1258)));
        Assert.Equal(new byte[] { 0x1B, (byte)'t', 0 }, EscPos.SelectCodeTable(Encoding.GetEncoding(437)));
        Assert.Empty(EscPos.SelectCodeTable(Encoding.GetEncoding(20127)));
    }
}
