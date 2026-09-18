using Bunit;
using Pos.App.Components.PublicOrdering;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class GuestOrderPageTests
{
    [Fact]
    public void Guest_page_renders_library_controls_shared_tiles_and_no_staff_actions()
    {
        using var context = new BunitContext();
        var menu = new SelfOrderMenu("Quán thử", "Chọn bàn", DateTimeOffset.MaxValue,
            [new("tea", "Trà <script>", "Nước", 42000,
                [
                    new("size", "Cỡ", OptionSelectionMode.Single, 1, 1, [new("large", "Lớn", 5000)]),
                    new("topping", "Topping", OptionSelectionMode.Multiple, 0, 3,
                    [
                        new("pearl", "Trân châu", 5000),
                        new("jelly", "Thạch", 4000),
                        new("cream", "Kem cheese", 7000)
                    ])
                ])],
            [new("table", "Tầng 1", "Bàn A")]);
        var page = context.Render<GuestOrderPage>(p => p.Add(x => x.MenuData, menu));
        Assert.Single(page.FindAll("[data-slot='dialog-trigger'][data-product]"));
        Assert.Equal(2, page.FindAll("[data-slot='combobox']").Count);
        Assert.Contains("Trà &lt;script&gt;", page.Markup);
        Assert.DoesNotContain("unsafe-eval", page.Markup);
        Assert.DoesNotContain("unpoly.min.js", page.Markup);
        Assert.DoesNotContain("Xác nhận thanh toán", page.Markup);
        Assert.DoesNotContain("Đổi giá", page.Markup);
        Assert.Contains("Sau khi gửi yêu cầu", page.Markup);
        Assert.Contains("Thanh toán với nhân viên tại bàn hoặc quầy.", page.Markup);
        Assert.Contains("text-xs", page.Find("#guest-status").ClassList);
        Assert.Single(page.FindAll("#guest-product-0 [data-slot='input']"));
        Assert.Equal("1", page.Find("#guest-product-0 [data-quantity]").GetAttribute("value"));
        Assert.Single(page.FindAll("#guest-product-0 [data-quantity-decrease]"));
        Assert.Single(page.FindAll("#guest-product-0 [data-quantity-increase]"));
        Assert.Single(page.FindAll("#guest-product-0 [data-add='0']"));
        var configurator = page.Find("#guest-product-0 [data-configurator='0']");
        Assert.Contains("overflow-y-auto", configurator.ClassList);
        Assert.Equal("0", configurator.GetAttribute("tabindex"));
        Assert.Single(page.FindAll("#guest-product-0 [data-option-value='large'][aria-pressed='false']"));
        Assert.Equal(3, page.FindAll("#guest-product-0 [data-option-group='1'] [data-option-value]").Count);
        var optionError = page.Find("#guest-product-0 [data-option-group='1'] [data-option-error]");
        Assert.Contains("space-y-2", optionError.ParentElement!.ClassList);
    }
}
