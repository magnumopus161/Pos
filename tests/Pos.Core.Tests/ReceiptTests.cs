using System.Text;
using Pos.Core;

namespace Pos.Core.Tests;

public class ReceiptTests
{
    private static Order SampleOrder(PaymentMethod method = PaymentMethod.Cash, decimal tendered = 200_000m)
    {
        var cart = new Cart();
        cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
        cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
        cart.Add(new Product("Tiramisu", 55_000m, "Bánh ngọt"));

        return Order.From(cart, "#ORD-1042", new DateTimeOffset(2026, 8, 29, 14, 30, 0, TimeSpan.FromHours(7)),
                          method, tendered);
    }

    [Fact]
    public void Every_line_fits_the_paper_width()
    {
        foreach (var width in new[] { Receipt.Width58, Receipt.Width80 })
        {
            var text = Receipt.Render(SampleOrder(), "Beans & Bills", width);
            var tooLong = text.Split('\n')
                              .Select(l => l.TrimEnd('\r'))
                              .Where(l => l.Length > width)
                              .ToList();

            Assert.True(tooLong.Count == 0,
                $"width {width}: {tooLong.Count} dòng tràn, ví dụ \"{tooLong.FirstOrDefault()}\"");
        }
    }

    [Fact]
    public void Totals_and_change_are_printed()
    {
        var text = Receipt.Render(SampleOrder(), "Beans & Bills");

        // 35.000 x2 + 55.000 = 125.000; VAT 8% = 10.000; total 135.000; tendered 200.000 -> change 65.000
        Assert.Contains("125.000 ₫", text);
        Assert.Contains("10.000 ₫", text);
        Assert.Contains("135.000 ₫", text);
        Assert.Contains("65.000 ₫", text);
    }

    [Fact]
    public void Completed_order_and_receipt_keep_the_rate_used_at_checkout()
    {
        var cart = new Cart();
        cart.SetVatRate(0.1m);
        cart.Add(new Product("Espresso", 30_000m, "Cà phê"));
        var order = Order.From(cart, "#ORD-VAT", DateTimeOffset.UnixEpoch, PaymentMethod.Cash, 40_000m);

        cart.SetVatRate(0.2m);
        var text = Receipt.Render(order, "Beans & Bills");

        Assert.Equal(0.1m, order.VatRate);
        Assert.Equal(3_000m, order.Tax);
        Assert.Contains("VAT 10%", text);
    }

    [Fact]
    public void Card_orders_print_the_method_instead_of_change()
    {
        var text = Receipt.Render(SampleOrder(PaymentMethod.Card, 0m), "Beans & Bills");

        Assert.Contains("Thẻ", text);
        Assert.DoesNotContain("Tiền thối", text);
    }

    [Fact]
    public void A_long_vietnamese_item_name_gets_its_own_line_and_is_not_cut_by_the_amount()
    {
        var cart = new Cart();
        cart.Add(new Product("Cà Phê Sữa Đá Trân Châu Đường Đen Size Lớn", 65_000m, "Cà phê"));
        var order = Order.From(cart, "#ORD-1", DateTimeOffset.UnixEpoch, PaymentMethod.Cash, 100_000m);

        var lines = Receipt.Render(order, "Beans & Bills").Split('\n').Select(l => l.TrimEnd('\r')).ToList();

        // The "qty x unit price ... amount" line must stand alone, never glued to the item name.
        Assert.Contains(lines, l => l.TrimStart().StartsWith("1 x 65.000") && l.EndsWith("65.000 ₫"));
    }

    [Fact]
    public void Zero_vat_omits_vat_row_and_keeps_currency_unit()
    {
        var cart = new Cart();
        cart.SetVatRate(0m);
        cart.Add(new Product("Cà Phê Đen", 25_000m, "Cà phê"));
        var order = Order.From(cart, "#ORD-ZERO-TAX", DateTimeOffset.UnixEpoch, PaymentMethod.Cash, 50_000m);

        var text = Receipt.Render(order, "Quán Hoa Sứ");

        Assert.DoesNotContain("VAT", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("25.000 ₫", text);
        Assert.Contains("50.000 ₫", text);
    }

    [Fact]
    public void Pair_keeps_the_amount_intact_and_trims_the_label()
    {
        var line = Receipt.Pair("Một nhãn rất dài không thể vừa", "999.999", 20);

        Assert.Equal(20, line.Length);
        Assert.EndsWith("999.999", line);
    }
}

public class EscPosTests
{
    private static Order CashOrder(PaymentMethod method = PaymentMethod.Cash)
    {
        var cart = new Cart();
        cart.Add(new Product("Espresso", 30_000m, "Cà phê"));
        return Order.From(cart, "#ORD-9", DateTimeOffset.UnixEpoch, method, 50_000m);
    }

    private static bool EndsWith(byte[] data, byte[] tail) =>
        data.Length >= tail.Length && data.TakeLast(tail.Length).SequenceEqual(tail);

    [Fact]
    public void Stream_starts_with_init_and_ends_with_a_cut()
    {
        var bytes = EscPos.Build(CashOrder(), "Beans & Bills", Encoding.ASCII);

        Assert.Equal(EscPos.Init, bytes.Take(2));
        Assert.True(EndsWith(bytes, EscPos.PartialCut), "luồng byte phải kết thúc bằng lệnh cắt giấy");
    }

    [Fact]
    public void Drawer_opens_for_cash_only()
    {
        var cash = EscPos.Build(CashOrder(), "Shop", Encoding.ASCII, openDrawer: true);
        var card = EscPos.Build(CashOrder(PaymentMethod.Card), "Shop", Encoding.ASCII, openDrawer: true);

        Assert.True(CashDrawerFeature.Enabled);
        Assert.True(EndsWith(cash, EscPos.OpenDrawer), "đơn tiền mặt khi bật mở két phải phát xung mở két");
        Assert.False(EndsWith(card, EscPos.OpenDrawer), "đơn thẻ không được mở ngăn kéo");
        Assert.True(EndsWith(card, EscPos.PartialCut));
    }

    [Fact]
    public void Drawer_stays_shut_when_not_requested()
    {
        var bytes = EscPos.Build(CashOrder(), "Shop", Encoding.ASCII, openDrawer: false);
        Assert.True(EndsWith(bytes, EscPos.PartialCut));
        Assert.False(EndsWith(bytes, EscPos.OpenDrawer));
    }

    [Fact]
    public void Stream_selects_the_printer_code_table_for_the_configured_encoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = EscPos.Build(CashOrder(), "Shop", Encoding.GetEncoding(1258));

        // Init first, then ESC t n: without the select the firmware prints cp1258 bytes with its
        // default table and every Vietnamese diacritic comes out as a random glyph.
        Assert.Equal(new byte[] { 0x1B, (byte)'t', 54 }, bytes.Skip(2).Take(3));
    }

    [Fact]
    public void Unknown_code_page_without_a_table_number_sends_no_select()
    {
        var bytes = EscPos.Build(CashOrder(), "Shop", Encoding.ASCII);
        Assert.Equal(EscPos.AlignLeft, bytes.Skip(2).Take(3).ToArray());
    }

    [Fact]
    public void Code_page_without_vietnamese_glyphs_falls_back_to_accents_stripped()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bytes = EscPos.Build(CashOrder(), "Quán Cà Phê Sữa Đá", Encoding.GetEncoding(437));
        var text = Encoding.GetEncoding(437).GetString(bytes);

        // The header is uppercased by the renderer; the fallback itself is what matters here.
        Assert.Contains("QUAN CA PHE SUA DA", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CA PHE SUA DA", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("?", text.Replace("ORD", ""));
    }
}
