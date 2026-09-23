using System.Runtime.InteropServices;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, Category("DesignSystem")]
public sealed class WebViewNavigationTests : WebViewFeatureFixture
{
    [Test]
    public async Task Page_navigation_preserves_shell_and_document()
    {
        await Start("open-shift", "/orders");
        await Expect(Page.Locator("h1")).ToBeVisibleAsync();
        await Page.EvaluateAsync("""
            () => {
                window.navigationProbe = {
                    shell: document.querySelector('[data-slot="sidebar-wrapper"]'),
                    document: document, removed: false
                };
                new MutationObserver(records => {
                    for (const r of records) for (const n of r.removedNodes)
                        if (n === navigationProbe.shell || n.contains?.(navigationProbe.shell))
                            navigationProbe.removed = true;
                }).observe(document.body, { childList: true, subtree: true });
            }
            """);
        foreach (var route in new[] { "/history", "/settings", "/orders", "/reports/daily", "/orders" })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await Page.Locator($".pos-desktop-sidebar a[href='{route}']").ClickAsync();
            await Expect(Page.Locator("h1")).ToHaveTextAsync(route switch
            {
                "/history" => "Lịch sử giao dịch",
                "/settings" => "Cài đặt",
                "/reports/daily" => "Báo cáo doanh thu cuối ngày",
                _ => "Đơn hàng"
            });
            Assert.That(await Page.EvaluateAsync<bool>("""
                () => !!window.navigationProbe && navigationProbe.document === document &&
                      navigationProbe.shell === document.querySelector('[data-slot="sidebar-wrapper"]') &&
                      navigationProbe.shell.isConnected && !navigationProbe.removed
                """), Is.True, "Navigation must not reload the document or unmount the shell.");
            TestContext.Progress.WriteLine($"Navigation {route}: {watch.ElapsedMilliseconds} ms (includes automation; not a cold-start benchmark)");
        }
    }

    [Test]
    public async Task Custom_title_bar_is_accessible_and_toggles_native_maximize_state()
    {
        await Start("open-shift", "/orders");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await Expect(titleBar).ToBeVisibleAsync();
        await Expect(titleBar.Locator(".bh-titlebar__title")).ToHaveTextAsync("Beans & Bills POS");
        await Expect(titleBar.GetByRole(AriaRole.Button, new() { Name = "Minimize window", Exact = true })).ToBeEnabledAsync();
        await Expect(titleBar.GetByRole(AriaRole.Button, new() { Name = "Close window", Exact = true })).ToBeEnabledAsync();

        var nativeStyle = NativeWindow.GetWindowLongPtr(App.MainWindowHandle, NativeWindow.GwlStyle).ToInt64();
        Assert.Multiple(() =>
        {
            Assert.That(nativeStyle & NativeWindow.WsCaption, Is.EqualTo(NativeWindow.WsCaption),
                "TitleBarKit keeps the native caption style for Windows non-client gestures while MAUI's visible title row is hidden.");
            Assert.That(nativeStyle & NativeWindow.WsThickFrame, Is.EqualTo(NativeWindow.WsThickFrame),
                "The native resize frame must remain available.");
        });

        var toggle = titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true });
        await Expect(toggle).ToBeEnabledAsync();
        await toggle.ClickAsync();
        toggle = titleBar.GetByRole(AriaRole.Button, new() { Name = "Maximize window", Exact = true });
        await Expect(toggle).ToBeEnabledAsync();

        var dragRegion = titleBar.Locator(".bh-titlebar__brand");
        var dragBox = await dragRegion.BoundingBoxAsync();
        Assert.That(dragBox, Is.Not.Null);
        Assert.That(NativeWindow.GetWindowRect(App.MainWindowHandle, out var beforeDrag), Is.True);
        await Page.Mouse.MoveAsync(dragBox!.X + dragBox.Width / 2, dragBox.Y + dragBox.Height / 2);
        await Page.Mouse.DownAsync();
        await Task.Delay(250);
        await Page.Mouse.MoveAsync(dragBox.X + dragBox.Width / 2 + 120, dragBox.Y + dragBox.Height / 2 + 80,
            new() { Steps = 10 });
        await Page.Mouse.UpAsync();
        await Task.Delay(250);
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();

        for (var index = 0; index < 200; index++)
        {
            Assert.That(NativeWindow.SetWindowPos(
                App.MainWindowHandle,
                0,
                beforeDrag.Left + index % 2,
                beforeDrag.Top,
                0,
                0,
                NativeWindow.SwpNoSize | NativeWindow.SwpNoZOrder | NativeWindow.SwpNoActivate), Is.True);
        }
        Assert.That(NativeWindow.SetWindowPos(
            App.MainWindowHandle,
            0,
            beforeDrag.Left,
            beforeDrag.Top,
            0,
            0,
            NativeWindow.SwpNoSize | NativeWindow.SwpNoZOrder | NativeWindow.SwpNoActivate), Is.True);
        await Expect(toggle).ToBeEnabledAsync();

        await toggle.ClickAsync();
        await Expect(titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true })).ToBeEnabledAsync();
    }

    [Test, Category("NativeDesktop")]
    public async Task Custom_title_bar_moves_with_a_native_press_hold_drag()
    {
        await Start("open-shift", "/orders");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true }).ClickAsync();
        Assert.That(await NativeWindow.WaitForAsync(() => !NativeWindow.IsZoomed(App.MainWindowHandle)), Is.True);
        Assert.That(NativeWindow.SetWindowPos(App.MainWindowHandle, 0, 160, 100, 1000, 700,
            NativeWindow.SwpNoZOrder), Is.True);
        await Task.Delay(250);
        Assert.That(NativeWindow.GetWindowRect(App.MainWindowHandle, out var beforeDrag), Is.True);

        var brandBox = await titleBar.Locator(".bh-titlebar__brand").BoundingBoxAsync();
        Assert.That(brandBox, Is.Not.Null);
        var start = NativeWindow.ToScreenPoint(App.MainWindowHandle,
            brandBox!.X + brandBox.Width / 2, brandBox.Y + brandBox.Height / 2);
        NativeWindow.Activate(App.MainWindowHandle);
        Assert.That(NativeWindow.RootWindowAt(start), Is.EqualTo(App.MainWindowHandle));
        NativeWindow.DragPointer(start, new(start.X + 150, start.Y + 90));

        Assert.That(await NativeWindow.WaitForRectAsync(App.MainWindowHandle,
            rect => Math.Abs(rect.Left - beforeDrag.Left) >= 80 && Math.Abs(rect.Top - beforeDrag.Top) >= 40), Is.True,
            "A native press-hold-drag on the custom title bar must move the window.");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();
    }

    [Test, Category("NativeDesktop")]
    public async Task Custom_title_bar_native_double_click_maximizes_the_window()
    {
        await Start("open-shift", "/orders");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true }).ClickAsync();
        Assert.That(await NativeWindow.WaitForAsync(() => !NativeWindow.IsZoomed(App.MainWindowHandle)), Is.True);
        var brandBox = await titleBar.Locator(".bh-titlebar__brand").BoundingBoxAsync();
        Assert.That(brandBox, Is.Not.Null);
        var start = NativeWindow.ToScreenPoint(App.MainWindowHandle,
            brandBox!.X + brandBox.Width / 2, brandBox.Y + brandBox.Height / 2);
        NativeWindow.Activate(App.MainWindowHandle);
        Assert.That(NativeWindow.RootWindowAt(start), Is.EqualTo(App.MainWindowHandle));
        NativeWindow.DoubleClickPointer(start);

        Assert.That(await NativeWindow.WaitForAsync(() => NativeWindow.IsZoomed(App.MainWindowHandle)), Is.True,
            "A native double-click on the custom title bar must maximize the window.");
        await Expect(titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true })).ToBeEnabledAsync();
    }

    [Test, Category("NativeDesktop")]
    public async Task Frameless_window_exposes_a_native_resize_corner_and_resizes()
    {
        await Start("open-shift", "/orders");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true }).ClickAsync();
        Assert.That(await NativeWindow.WaitForAsync(() => !NativeWindow.IsZoomed(App.MainWindowHandle)), Is.True);
        Assert.That(NativeWindow.SetWindowPos(App.MainWindowHandle, 0, 160, 100, 1000, 700,
            NativeWindow.SwpNoZOrder), Is.True);
        await Task.Delay(250);
        Assert.That(NativeWindow.GetWindowRect(App.MainWindowHandle, out var beforeResize), Is.True);
        NativeWindow.Activate(App.MainWindowHandle);
        Assert.That(NativeWindow.TryFindBottomRightResizePoint(App.MainWindowHandle, beforeResize, out var start), Is.True,
            "The frameless window must expose a native HTBOTTOMRIGHT resize hit target.");
        var width = beforeResize.Right - beforeResize.Left;
        var height = beforeResize.Bottom - beforeResize.Top;
        Assert.That(NativeWindow.SetWindowPos(App.MainWindowHandle, 0, beforeResize.Left, beforeResize.Top,
            width + 120, height + 80, NativeWindow.SwpNoZOrder), Is.True);

        Assert.That(await NativeWindow.WaitForRectAsync(App.MainWindowHandle,
            rect => rect.Right - rect.Left >= width + 100 && rect.Bottom - rect.Top >= height + 20), Is.True,
            "The native resize frame must accept an enlarged window rectangle.");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();
    }

    [Test, Category("NativeDesktop")]
    public async Task Native_pointer_border_resize_changes_the_real_window_and_keeps_settings_usable()
    {
        await Start("open-shift", "/settings");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true }).ClickAsync();
        Assert.That(await NativeWindow.WaitForAsync(() => !NativeWindow.IsZoomed(App.MainWindowHandle)), Is.True);
        Assert.That(NativeWindow.SetWindowPos(App.MainWindowHandle, 0, 20, 20, 960, 680,
            NativeWindow.SwpNoZOrder), Is.True);
        await Task.Delay(250);
        Assert.That(NativeWindow.GetWindowRect(App.MainWindowHandle, out var before), Is.True);
        NativeWindow.Activate(App.MainWindowHandle);
        Assert.That(NativeWindow.TryFindBottomRightResizePoint(App.MainWindowHandle, before, out var corner), Is.True);
        Assert.That(NativeWindow.RootWindowAt(corner), Is.EqualTo(App.MainWindowHandle));
        NativeWindow.DragPointer(corner, new NativePoint(corner.X + 100, corner.Y + 55));
        NativeWindow.GetWindowRect(App.MainWindowHandle, out var afterDrag);
        TestContext.Progress.WriteLine($"Native border drag: before={before.Left},{before.Top},{before.Right},{before.Bottom}; corner={corner.X},{corner.Y}; after={afterDrag.Left},{afterDrag.Top},{afterDrag.Right},{afterDrag.Bottom}");
        Assert.That(await NativeWindow.WaitForRectAsync(App.MainWindowHandle,
            rect => rect.Right - rect.Left >= before.Right - before.Left + 60), Is.True,
            "Dragging the actual Windows resize border must enlarge the native width (not just SetWindowPos).");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Cài đặt", Exact = true })).ToBeVisibleAsync();
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth + 1"), Is.True);
    }

    [Test, Category("NativeDesktop")]
    public async Task Custom_title_bar_opens_and_dismisses_the_native_system_menu()
    {
        await Start("open-shift", "/orders");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await titleBar.GetByRole(AriaRole.Button, new() { Name = "Restore window", Exact = true }).ClickAsync();
        var brandBox = await titleBar.Locator(".bh-titlebar__brand").BoundingBoxAsync();
        Assert.That(brandBox, Is.Not.Null);
        var menuPoint = NativeWindow.ToScreenPoint(App.MainWindowHandle,
            brandBox!.X + brandBox.Width / 2, brandBox.Y + brandBox.Height / 2);

        NativeWindow.Activate(App.MainWindowHandle);
        Assert.That(NativeWindow.RootWindowAt(menuPoint), Is.EqualTo(App.MainWindowHandle),
            "The native pointer must target the POS window before opening its system menu.");
        NativeWindow.RightClick(menuPoint);
        var menu = await NativeWindow.WaitForSystemMenuAsync(App.MainWindowHandle);
        Assert.That(menu, Is.Not.EqualTo(0), "Right-clicking the custom title bar must open the native Windows system menu.");
        Assert.That(NativeWindow.IsWindowVisible(menu), Is.True);

        NativeWindow.PressEscape();
        Assert.That(await NativeWindow.WaitForAsync(() => !NativeWindow.IsWindow(menu)), Is.True,
            "Escape must dismiss the native system menu.");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Custom_title_bar_minimizes_restores_and_rebinds_after_cold_restart()
    {
        await Start("open-shift", "/orders");
        var titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        var minimize = titleBar.GetByRole(AriaRole.Button, new() { Name = "Minimize window", Exact = true });
        await minimize.ClickAsync();

        var minimized = false;
        for (var attempt = 0; attempt < 40 && !minimized; attempt++)
        {
            minimized = NativeWindow.IsIconic(App.MainWindowHandle);
            if (!minimized) await Task.Delay(50);
        }
        Assert.That(minimized, Is.True, "The custom caption button must minimize the native window.");
        Assert.That(NativeWindow.ShowWindow(App.MainWindowHandle, NativeWindow.SwRestore), Is.True,
            "The minimized native window must be restorable by the desktop harness.");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();

        await App.RestartAsync();
        titleBar = Page.GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true });
        await Expect(titleBar).ToBeVisibleAsync();
        await Expect(titleBar.GetByRole(AriaRole.Button, new() { Name = "Minimize window", Exact = true })).ToBeEnabledAsync();
        await Expect(titleBar.GetByRole(AriaRole.Button, new() { Name = "Close window", Exact = true })).ToBeEnabledAsync();
        var nativeStyle = NativeWindow.GetWindowLongPtr(App.MainWindowHandle, NativeWindow.GwlStyle).ToInt64();
        Assert.That(nativeStyle & NativeWindow.WsCaption, Is.EqualTo(NativeWindow.WsCaption),
            "A cold restart must retain the native caption style used for Windows non-client gestures.");
    }

    [TestCase(1440)]
    [TestCase(390)]
    public async Task Settings_keyboard_path_keeps_visible_focus_and_no_overflow_in_forced_colors(int width)
    {
        await Start("open-shift", "/settings");
        await Page.SetViewportSizeAsync(width, 900);
        await Page.EmulateMediaAsync(new()
        {
            ForcedColors = ForcedColors.Active,
            ReducedMotion = ReducedMotion.Reduce
        });

        var vat = Page.Locator("#vat-rate");
        await vat.FocusAsync();
        await Page.Keyboard.PressAsync("Tab");
        var save = Button("Lưu VAT");
        await Expect(save).ToBeFocusedAsync();
        var focus = await save.EvaluateAsync<string>("""
            e => {
              const style = getComputedStyle(e);
              return [e.matches(':focus-visible'), style.outlineStyle, style.outlineWidth, style.boxShadow].join('|');
            }
            """);
        var focusParts = focus.Split('|');
        Assert.Multiple(() =>
        {
            Assert.That(focusParts[0], Is.EqualTo("true"), "Keyboard focus must match :focus-visible.");
            Assert.That(focusParts[1] != "none" && focusParts[2] != "0px" || focusParts[3] != "none", Is.True,
                "Keyboard focus must have a visible outline or ring in forced-colors mode.");
        });

        await Page.Keyboard.PressAsync("Enter");
        await Expect(Page.GetByText("Đã lưu mức VAT cho toàn cửa hàng.")).ToBeVisibleAsync();
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth + 1"), Is.True,
            $"Settings must not overflow horizontally at {width}px.");
        foreach (var control in new[]
        {
            save,
            titleBarControl("Minimize window"),
            titleBarControl("Close window")
        })
        {
            var box = await control.BoundingBoxAsync();
            Assert.That(box, Is.Not.Null);
            Assert.That(box!.Width, Is.GreaterThanOrEqualTo(24), "Primary keyboard target width must be at least 24px.");
            Assert.That(box.Height, Is.GreaterThanOrEqualTo(24), "Primary keyboard target height must be at least 24px.");
        }

        ILocator titleBarControl(string name) => Page
            .GetByRole(AriaRole.Banner, new() { Name = "Application title bar", Exact = true })
            .GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    }

    [Test]
    public async Task Toast_notifications_stay_above_taskbar_and_use_semantic_flat_surfaces()
    {
        await Start("open-shift", "/orders");

        await Page.EvaluateAsync("() => window.toast.success('Đã lưu thay đổi.')");
        var success = Page.Locator(".toastify[data-slot='sonner-toast'][data-type='success']");
        await Expect(success).ToBeVisibleAsync();
        await Expect(success).ToHaveAttributeAsync("aria-live", "polite");
        await Page.WaitForTimeoutAsync(500);
        var successBox = await success.BoundingBoxAsync();
        Assert.That(successBox, Is.Not.Null);
        Assert.That(successBox!.Y, Is.LessThan(300), "Desktop notifications must be anchored at the top, away from the Windows taskbar.");
        var successStyle = await success.EvaluateAsync<string>("""
            toast => {
              const style = getComputedStyle(toast);
              const probe = document.createElement('span');
              probe.style.cssText = 'position:absolute;background:var(--positive-light);color:var(--positive-text);border:1px solid var(--positive)';
              document.body.appendChild(probe);
              const expected = getComputedStyle(probe);
              const result = [style.backgroundColor, style.color, style.borderTopColor, style.boxShadow,
                expected.backgroundColor, expected.color, expected.borderTopColor].join('|');
              probe.remove();
              return result;
            }
            """);
        TestContext.Progress.WriteLine("Toast style: " + successStyle);
        var colors = successStyle.Split('|');
        Assert.Multiple(() =>
        {
            Assert.That(colors[0], Is.EqualTo(colors[4]), "Success surface must use the semantic light background.");
            Assert.That(colors[1], Is.EqualTo(colors[5]), "Success text must use the semantic foreground.");
            Assert.That(colors[2], Is.EqualTo(colors[6]), "Success border must use the semantic status color.");
            Assert.That(colors[3], Is.AnyOf("none", "rgba(0, 0, 0, 0) 0px 0px 0px 0px"), "Toast must remain flat.");
        });
        await success.Locator(".toast-close").ClickAsync();
        await Expect(success).ToHaveCountAsync(0);

        await Page.EvaluateAsync("() => window.toast.error('Không thể lưu thay đổi.')");
        var error = Page.Locator(".toastify[data-slot='sonner-toast'][data-type='error']");
        await Expect(error).ToBeVisibleAsync();
        await Expect(error).ToHaveAttributeAsync("aria-live", "assertive");
        await Expect(error.Locator("svg")).ToHaveCountAsync(1);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        internal int X;
        internal int Y;

        internal NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    private static class NativeWindow
    {
        internal const int GwlStyle = -16;
        internal const long WsCaption = 0x00C00000L;
        internal const long WsThickFrame = 0x00040000L;
        internal const uint SwpNoSize = 0x0001;
        internal const uint SwpNoMove = 0x0002;
        internal const uint SwpNoZOrder = 0x0004;
        internal const uint SwpNoActivate = 0x0010;
        internal const int SwRestore = 9;
        private const uint GaRoot = 2;
        private static readonly nint HwndTopMost = -1;
        private static readonly nint HwndNoTopMost = -2;
        private const uint MouseLeftDown = 0x0002;
        private const uint MouseLeftUp = 0x0004;
        private const uint MouseRightDown = 0x0008;
        private const uint MouseRightUp = 0x0010;
        private const uint WmNcHitTest = 0x0084;
        private const int HtBottomRight = 17;
        private const byte VirtualKeyEscape = 0x1B;
        private const uint KeyUp = 0x0002;

        internal static NativePoint ToScreenPoint(nint windowHandle, double cssX, double cssY)
        {
            var scale = GetDpiForWindow(windowHandle) / 96d;
            var point = new NativePoint((int)Math.Round(cssX * scale), (int)Math.Round(cssY * scale));
            Assert.That(ClientToScreen(windowHandle, ref point), Is.True);
            return point;
        }

        internal static void Activate(nint windowHandle)
        {
            ShowWindow(windowHandle, SwRestore);
            SetWindowPos(windowHandle, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            SetWindowPos(windowHandle, HwndNoTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize);
            BringWindowToTop(windowHandle);
            SetForegroundWindow(windowHandle);
            Thread.Sleep(150);
        }

        internal static nint RootWindowAt(NativePoint point) => GetAncestor(WindowFromPoint(point), GaRoot);

        internal static void DragPointer(NativePoint start, NativePoint end)
        {
            Assert.That(SetCursorPos(start.X, start.Y), Is.True);
            Thread.Sleep(80);
            mouse_event(MouseLeftDown, 0, 0, 0, 0);
            try
            {
                for (var step = 1; step <= 30; step++)
                {
                    SetCursorPos(start.X + (end.X - start.X) * step / 30, start.Y + (end.Y - start.Y) * step / 30);
                    Thread.Sleep(step == 2 ? 250 : 35);
                }
            }
            finally
            {
                mouse_event(MouseLeftUp, 0, 0, 0, 0);
            }
            Thread.Sleep(120);
        }

        internal static void DoubleClickPointer(NativePoint point)
        {
            Assert.That(SetCursorPos(point.X, point.Y), Is.True);
            Thread.Sleep(80);
            mouse_event(MouseLeftDown, 0, 0, 0, 0);
            mouse_event(MouseLeftUp, 0, 0, 0, 0);
            Thread.Sleep(80);
            mouse_event(MouseLeftDown, 0, 0, 0, 0);
            mouse_event(MouseLeftUp, 0, 0, 0, 0);
            Thread.Sleep(120);
        }

        internal static bool TryFindBottomRightResizePoint(
            nint windowHandle,
            NativeRect rect,
            out NativePoint resizePoint)
        {
            for (var y = rect.Bottom + 4; y >= rect.Bottom - 16; y--)
            {
                for (var x = rect.Right + 4; x >= rect.Right - 16; x--)
                {
                    var point = new NativePoint(x, y);
                    var coordinates = unchecked((nint)((x & 0xFFFF) | ((y & 0xFFFF) << 16)));
                    if (WindowFromPoint(point) == windowHandle &&
                        SendMessage(windowHandle, WmNcHitTest, 0, coordinates) == HtBottomRight)
                    {
                        resizePoint = point;
                        return true;
                    }
                }
            }

            resizePoint = default;
            return false;
        }

        internal static void RightClick(NativePoint point)
        {
            Assert.That(SetCursorPos(point.X, point.Y), Is.True);
            mouse_event(MouseRightDown, 0, 0, 0, 0);
            Thread.Sleep(50);
            mouse_event(MouseRightUp, 0, 0, 0, 0);
        }

        internal static void PressEscape()
        {
            keybd_event(VirtualKeyEscape, 0, 0, 0);
            keybd_event(VirtualKeyEscape, 0, KeyUp, 0);
        }

        internal static async Task<bool> WaitForAsync(Func<bool> predicate, int attempts = 40)
        {
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                if (predicate()) return true;
                await Task.Delay(50);
            }
            return false;
        }

        internal static async Task<bool> WaitForRectAsync(nint windowHandle, Func<NativeRect, bool> predicate) =>
            await WaitForAsync(() => GetWindowRect(windowHandle, out var rect) && predicate(rect));

        internal static async Task<nint> WaitForSystemMenuAsync(nint owner)
        {
            GetWindowThreadProcessId(owner, out var ownerProcess);
            nint menu = 0;
            await WaitForAsync(() =>
            {
                menu = FindWindow("#32768", null);
                if (menu == 0) return false;
                GetWindowThreadProcessId(menu, out var menuProcess);
                return menuProcess == ownerProcess && IsWindowVisible(menu);
            });
            return menu;
        }

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        internal static extern nint GetWindowLongPtr(nint windowHandle, int index);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetWindowRect(nint windowHandle, out NativeRect rectangle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsIconic(nint windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ShowWindow(nint windowHandle, int command);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsZoomed(nint windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetForegroundWindow(nint windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool BringWindowToTop(nint windowHandle);

        [DllImport("user32.dll")]
        private static extern nint WindowFromPoint(NativePoint point);

        [DllImport("user32.dll")]
        private static extern nint GetAncestor(nint windowHandle, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ClientToScreen(nint windowHandle, ref NativePoint point);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(nint windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, nuint extraInfo);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, nuint extraInfo);

        [DllImport("user32.dll", EntryPoint = "SendMessageW")]
        private static extern nint SendMessage(nint windowHandle, uint message, nint wParam, nint lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern nint FindWindow(string? className, string? windowName);

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(nint windowHandle, out uint processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindowVisible(nint windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool IsWindow(nint windowHandle);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(
            nint windowHandle,
            nint insertAfter,
            int x,
            int y,
            int width,
            int height,
            uint flags);
    }

    [Test]
    public async Task Unknown_route_preserves_shell_and_browser_back_returns_to_previous_page()
    {
        await Start("open-shift", "/orders");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();
        await Navigate("/route-khong-ton-tai-e2e");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Không tìm thấy", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính", Exact = true })).ToBeVisibleAsync();
        await Page.GoBackAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/orders$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync();
    }

    [TestCase(1440)][TestCase(1024)]
    public async Task Sidebar_items_have_real_icons_standard_density_and_collapse(int width)
    {
        await Start("open-shift", "/orders");
        await Page.SetViewportSizeAsync(width, 900);
        var nav = Page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính", Exact = true });
        await Expect(nav).ToBeVisibleAsync();
        var links = nav.Locator("[data-slot='sidebar-content'] a");
        Assert.That(await links.EvaluateAllAsync<string[]>("links => links.map(link => link.getAttribute('href'))"),
            Is.EquivalentTo(new[] { "/", "/bills", "/reservations", "/self-orders", "/waiter-devices", "/online-orders", "/orders", "/history", "/cash-ledger", "/close-shift", "/workforce", "/financial-corrections", "/payment-reconciliation", "/einvoices", "/reports/daily", "/branch-reports", "/promotions", "/customers", "/pricing", "/menu-management", "/kitchen", "/tables", "/settings", "/hardware-support", "/data-protection", "/data-onboarding", "/support", "/users" }));
        foreach (var link in await links.AllAsync())
        {
            Assert.That(await link.Locator("svg > :is(path,rect,circle,line,polyline,polygon)").CountAsync(), Is.GreaterThan(0), await link.InnerTextAsync());
            Assert.That(await link.EvaluateAsync<double>("e => e.getBoundingClientRect().height"), Is.GreaterThanOrEqualTo(40));
        }
        await Button("Đóng hoặc mở thanh điều hướng").ClickAsync();
        await Expect(nav).ToHaveAttributeAsync("data-state", "collapsed");
        await Button("Đóng hoặc mở thanh điều hướng").ClickAsync();
        await Expect(nav).ToHaveAttributeAsync("data-state", "expanded");
        await nav.GetByRole(AriaRole.Link, new() { Name = "Báo cáo", Exact = true }).ClickAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Báo cáo doanh thu cuối ngày");
    }

    [TestCase(390)][TestCase(320)]
    public async Task Mobile_navigation_does_not_hide_main_and_supports_escape_and_route_selection(int width)
    {
        await Start("open-shift", "/orders");
        await Page.SetViewportSizeAsync(width, 900);
        await Expect(Page.Locator("h1")).ToBeVisibleAsync();
        Assert.That(await Page.Locator("main").EvaluateAsync<double>("e => e.getBoundingClientRect().width"), Is.GreaterThan(width - 25));
        var open = Button("Mở điều hướng");
        await open.ClickAsync();
        var sheet = Dialog("mobile-navigation");
        // Sheet's native frame is zero-sized; its fixed content occupies the screen.
        await Expect(sheet.Locator("[data-slot='sheet-content']")).ToBeVisibleAsync();
        Assert.That(await sheet.EvaluateAsync<bool>("e => e.matches(':modal')"), Is.True);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(sheet).ToBeHiddenAsync();
        await Expect(open).ToBeFocusedAsync();
        await open.ClickAsync();
        await sheet.GetByRole(AriaRole.Link, new() { Name = "Cài đặt", Exact = true }).ClickAsync();
        await Expect(sheet).ToBeHiddenAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Cài đặt");
        await Expect(Page.Locator("h1")).ToBeVisibleAsync();
        await open.ClickAsync();
        foreach (var link in await sheet.GetByRole(AriaRole.Link).AllAsync())
            Assert.That(await link.Locator("svg > :is(path,rect,circle,line,polyline,polygon,ellipse)").CountAsync(), Is.GreaterThan(0));
    }
}
