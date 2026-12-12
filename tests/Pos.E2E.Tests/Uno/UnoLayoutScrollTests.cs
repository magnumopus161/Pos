using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Scroll-shell regression: the LAN pages once offered two entries for one feature and painted a second scrollbar
/// next to the page scroller. This drives the real shell at terminal widths and asserts one vertical bar, no
/// horizontal bar, and that only the LAN entry for the current role is listed.
/// </summary>
[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoLayoutScrollTests
{
    private static readonly string[] Routes =
    [
        "Thiết bị phục vụ",
        "Cài đặt",
        "Bàn",
        "Khách hàng",
        "Sao lưu dữ liệu",
        "Hỗ trợ"
    ];

    [Test]
    public async Task Pages_expose_a_single_vertical_scrollbar_at_terminal_widths()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        foreach (var (width, height) in new[] { (1280, 800), (1024, 640) })
        {
            await app.ResizeWindowAsync(width, height);
            foreach (var route in Routes)
            {
                await app.Ui.NavigateAndAssertAsync(route, route == "Cài đặt" ? "Chính sách thuế VAT toàn cửa hàng" : "");

                var (vertical, horizontal, maxStacked, detail) = await app.Ui.WaitForStableScrollbarsAsync();
                Assert.That(horizontal, Is.EqualTo(0),
                    $"{route} at {width}x{height} shows a horizontal scrollbar next to the page scroller: {detail}");
                Assert.That(maxStacked, Is.LessThanOrEqualTo(1),
                    $"{route} at {width}x{height} stacks {vertical} vertical scrollbars in one column: {detail}");
            }
        }
    }

    [Test]
    public async Task Local_machine_lists_waiter_devices_but_not_the_server_join()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Thiết bị phục vụ", "Thiết bị đã ghép nối");
        var texts = app.Ui.GetAllTexts();
        Assert.That(texts, Contains.Item("Thiết bị phục vụ"), "the waiter-device entry must stay reachable");
        Assert.That(texts, Does.Not.Contain("Kết nối máy chủ LAN"),
            "a Local/Server machine hosted the server, so the client join must not be listed");

        // The page header states which machine it belongs to.
        Assert.That(app.Ui.HasText("Dùng trên máy chủ", exactMatch: false), Is.True);
    }
}
