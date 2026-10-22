using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

/// <summary>
/// Physical WebView touch/DOM diagnostic over WLAN using the manual endpoint UI, NOT discovery acceptance.
/// Native IME visibility, OS gesture/cutout avoidance and rotations remain manual hardware UAT.
/// </summary>
[TestFixture, NonParallelizable]
[Category("WebView"), Category("PhysicalAndroid"), Category("LanWifiDiagnostic")]
[Category("MobileNavigation"), Category("DesignSystem")]
public sealed class WebViewPhysicalAndroidMobileTests
{
    private const string Dock = ".pos-bottom-nav [data-slot='floating-dock-desktop']";

    public static IEnumerable<TestCaseData> Devices() => PhysicalAndroidApp.RequestedSerials.Select((serial, index) =>
        new TestCaseData(serial).SetName("{m}_device" + (index + 1)));

    [TestCaseSource(nameof(Devices))]
    public async Task Manual_endpoint_WLAN_diagnostic_checks_field_errors_and_held_touch_without_zoom(string serial)
    {
        Assert.That(Environment.GetEnvironmentVariable("POS_E2E_ANDROID_TRANSPORT"), Is.EqualTo("wifi"),
            "Mobile diagnostic requires WLAN, not USB reverse.");
        await using var fixture = await PhysicalAndroidLanFixture.CreateAsync();
        Assert.That(fixture.UsbTransport, Is.False);
        var client = await fixture.AddClientAsync(serial); // Checks actual WLAN route and no owned-port reverse.
        var page = client.Page;
        var evidence = new Dictionary<string, object>();
        ICDPSession? touch = null;
        try
        {
            // Manual operator endpoint selection deliberately avoids the currently unaccepted UDP discovery path.
            // Never put the endpoint, credentials or page URL into assertion messages/evidence.
            await page.Locator("#lan-server-endpoint").FillAsync(fixture.Origin.AbsoluteUri);
            await page.Locator("#lan-server-endpoint").BlurAsync();
            await page.Locator("#lan-pairing-one-tap").ClickAsync();
            await fixture.Server.Page.Locator("#lan-pairing-request").WaitForAsync(new() { Timeout = 60_000 });
            await fixture.Server.Page.Locator("#lan-pairing-approve").ClickAsync();
            await page.Locator("#username").WaitForAsync(new() { Timeout = 60_000 });
            touch = await page.Context.NewCDPSessionAsync(page);

            await page.Locator("#username").FillAsync("");
            await page.Locator("#password").FillAsync("");
            await client.BlurAsync();
            await TapAsync(touch, page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }));
            foreach (var id in new[] { "username", "password" })
            {
                var control = page.Locator("#" + id);
                var error = page.Locator("#" + id + "-error");
                await Assertions.Expect(error).ToBeVisibleAsync();
                await Assertions.Expect(control).ToHaveAttributeAsync("aria-invalid", "true");
                await Assertions.Expect(control).ToHaveAttributeAsync("aria-describedby", id + "-error");
                var metrics = await control.EvaluateAsync<JsonElement>("""
                    e => {
                        const field = e.closest('[data-slot="field"]');
                        const error = field?.querySelector('[data-slot="field-error"]');
                        const label = field?.querySelector('[data-slot="field-label"]');
                        const r = e.getBoundingClientRect(), er = error?.getBoundingClientRect();
                        return { invalid: field?.dataset.invalid === 'true', local: error?.id === e.id + '-error',
                            below: !!er && er.top >= r.bottom - 1,
                            errorSize: error && getComputedStyle(error).fontSize,
                            errorWeight: error && getComputedStyle(error).fontWeight,
                            labelSize: label && getComputedStyle(label).fontSize,
                            labelWeight: label && getComputedStyle(label).fontWeight };
                    }
                    """);
                evidence[id + "-validation"] = metrics;
                Assert.Multiple(() =>
                {
                    foreach (var key in new[] { "invalid", "local", "below" })
                        Assert.That(metrics.GetProperty(key).GetBoolean(), Is.True, id + " " + key);
                    Assert.That(metrics.GetProperty("errorSize").GetString(), Is.EqualTo("12px"));
                    Assert.That(metrics.GetProperty("errorWeight").GetString(), Is.EqualTo("400"));
                    Assert.That(metrics.GetProperty("labelSize").GetString(), Is.EqualTo("12px"));
                    Assert.That(metrics.GetProperty("labelWeight").GetString(), Is.EqualTo("500"));
                });
            }
            await client.CaptureAsync("mobile-login-field-errors");
            await page.Locator("#username").FillAsync("admin-e2e");
            await page.Locator("#username").BlurAsync();
            await Assertions.Expect(page.Locator("#username-error")).ToHaveCountAsync(0);
            await Assertions.Expect(page.Locator("#password-error")).ToBeVisibleAsync();
            await page.Locator("#password").FillAsync(PhysicalAndroidLanFixture.Password);
            await page.Locator("#password").BlurAsync();
            await Assertions.Expect(page.Locator("#password-error")).ToHaveCountAsync(0);
            await PhysicalAndroidLanFixture.LoginAsync(client);
            await client.BlurAsync();
            await page.EvaluateAsync("async () => { await document.fonts.ready; }");
            await Assertions.Expect(page.Locator(Dock)).ToBeVisibleAsync();

            var bills = page.Locator(Dock + " a[data-nav-tab='/bills']");
            var resting = await MeasureTileAsync(bills);
            evidence["dock-resting"] = resting;
            // A bare Input.dispatchTouchEvent(touchStart) never established :active on this WebView (observed on the
            // real device). A synthesized tap gesture with a long duration holds a real compositor touch; the CDP
            // call completes only after release, so it runs concurrently while the held state is measured.
            await bills.ScrollIntoViewIfNeededAsync();
            var bounds = await bills.BoundingBoxAsync();
            Assert.That(bounds, Is.Not.Null, "Touch target must have a rendered box.");
            var hold = touch.SendAsync("Input.synthesizeTapGesture", new Dictionary<string, object>
            {
                ["x"] = bounds!.X + bounds.Width / 2, ["y"] = bounds.Y + bounds.Height / 2,
                ["duration"] = 2500, ["tapCount"] = 1, ["gestureSourceType"] = "touch"
            });
            try
            {
                await page.WaitForFunctionAsync("() => document.querySelector(\".pos-bottom-nav [data-slot='floating-dock-desktop'] a[data-nav-tab='/bills']\")?.matches(':active') === true",
                    null, new() { Timeout = 2_000 });
                var held = await MeasureTileAsync(bills);
                evidence["dock-held"] = held;
                Assert.That(held.GetProperty("active").GetBoolean(), Is.True, "Touch must exercise a held active link.");
                AssertNoZoom(resting, held);
            }
            finally { await hold; }
            // A 2.5 s press is a long-press and need not navigate; record whether it did, then use a normal tap.
            evidence["longPressNavigated"] = Regex.IsMatch(new Uri(page.Url).AbsolutePath, "^/bills/?$");
            if (!(bool)evidence["longPressNavigated"]) await TapAsync(touch, bills);
            await Assertions.Expect(page).ToHaveURLAsync(new Regex("/bills(\\?|$)"));
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Bill đang mở", Exact = true })).ToBeVisibleAsync();
            await Assertions.Expect(bills).ToHaveAttributeAsync("aria-current", "page");
            await Assertions.Expect(page.Locator(Dock + " a[aria-current='page']")).ToHaveCountAsync(1);
            var released = await MeasureTileAsync(bills);
            evidence["dock-released"] = released;
            AssertNoZoom(resting, released);
            await client.CaptureAsync("mobile-dock-touch-released");

            await TapAsync(touch, page.Locator(Dock + " a[data-nav-tab='/functions']"));
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Chức năng", Exact = true })).ToBeVisibleAsync();
            await Assertions.Expect(page.Locator(Dock + " a[data-nav-tab='/functions']")).ToHaveAttributeAsync("aria-current", "page");
            await TapAsync(touch, page.Locator(Dock + " a[data-nav-tab='/']"));
            var search = page.GetByPlaceholder("Tìm kiếm sản phẩm...");
            await search.WaitForAsync();
            await client.BlurAsync();
            var beforeFocus = await MeasureViewportAsync(page);
            evidence["before-search-focus"] = beforeFocus;
            await TapAsync(touch, search);
            await PhysicalAndroidApp.EventuallyAsync(() => search.EvaluateAsync<bool>("e => document.activeElement === e"), "Search focus after physical WebView touch");
            // Wait across real rendering frames, not viewport emulation or OS keyboard/rotation settings.
            await page.EvaluateAsync("() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)))");
            var focused = await MeasureViewportAsync(page);
            evidence["search-focused"] = focused;
            evidence["keyboardViewportContractionObserved"] =
                beforeFocus.GetProperty("viewportHeight").GetDouble() - focused.GetProperty("viewportHeight").GetDouble() > 50;
            Assert.That(focused.GetProperty("horizontalOverflow").GetBoolean(), Is.False);
            Assert.That(focused.GetProperty("dockInViewport").GetBoolean(), Is.True);
            Assert.That(focused.GetProperty("contentAboveDock").GetBoolean(), Is.True);
            Assert.That(focused.GetProperty("dockPosition").GetString(), Is.Not.EqualTo("fixed"));
            Assert.That(focused.GetProperty("dockPaddingBottom").GetDouble(),
                Is.EqualTo(focused.GetProperty("safeAreaBottom").GetDouble()).Within(1),
                "Dock must apply the inset reported by this WebView; zero is not cutout acceptance.");
            // Contraction is only DOM evidence. No contraction is NOT a native-IME pass.
            evidence["limitations"] = "Diagnostic only: native IME visibility/occlusion, nonzero safe-area, OS navigation modes and rotation require manual UAT.";
            await client.CaptureAsync("mobile-search-focused-ime-not-accepted");
            await client.BlurAsync();
            evidence["after-search-blur"] = await MeasureViewportAsync(page);
            Assert.That(fixture.Count("orders"), Is.Zero, "This UI diagnostic must not create any order.");
            await client.AssertNoLocalDatabaseAsync();
            await Assertions.Expect(page.Locator("#blazor-error-ui")).Not.ToBeVisibleAsync();
            client.AssertNoRendererErrors();
        }
        finally
        {
            if (touch is not null)
            {
                // Every started gesture already releases in its own finally. A second touchEnd without
                // an active gesture is a CDP protocol error and must not mask the original assertion.
                try { await touch.DetachAsync(); }
                catch (PlaywrightException) { evidence["cdpDetachFailed"] = true; }
            }
            var path = Path.Combine(client.EvidenceDirectory, "mobile-diagnostic-geometry.json");
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true }));
            TestContext.AddTestAttachment(path);
            await client.CaptureAsync("mobile-diagnostic-final");
        }
    }

    private static async Task TouchStartAsync(ICDPSession session, ILocator target)
    {
        await target.ScrollIntoViewIfNeededAsync();
        var bounds = await target.BoundingBoxAsync();
        Assert.That(bounds, Is.Not.Null, "Touch target must have a rendered box.");
        await session.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        {
            ["type"] = "touchStart",
            ["touchPoints"] = new[] { new { x = bounds!.X + bounds.Width / 2, y = bounds.Y + bounds.Height / 2, id = 1 } }
        });
    }

    private static Task TouchEndAsync(ICDPSession session) =>
        session.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });

    private static async Task TapAsync(ICDPSession session, ILocator target)
    {
        try { await TouchStartAsync(session, target); }
        finally { await TouchEndAsync(session); }
    }

    private static Task<JsonElement> MeasureTileAsync(ILocator item) => item.EvaluateAsync<JsonElement>("""
        e => {
            const tile = e.querySelector('[data-slot="floating-dock-tile"]');
            const icon = e.querySelector('[data-slot="floating-dock-icon"]');
            const r = e.getBoundingClientRect(), t = tile.getBoundingClientRect(), i = icon.getBoundingClientRect();
            return { active:e.matches(':active'), width:r.width, height:r.height,
                tileWidth:t.width, tileHeight:t.height, iconWidth:i.width, iconHeight:i.height,
                itemTransform:getComputedStyle(e).transform, itemScale:getComputedStyle(e).scale,
                tileTransform:getComputedStyle(tile).transform, tileScale:getComputedStyle(tile).scale,
                viewportScale:window.visualViewport?.scale ?? 1 };
        }
        """);

    private static void AssertNoZoom(JsonElement resting, JsonElement sample)
    {
        Assert.Multiple(() =>
        {
            foreach (var key in new[] { "width", "height", "tileWidth", "tileHeight", "iconWidth", "iconHeight" })
            {
                Assert.That(resting.GetProperty(key).GetDouble(), Is.GreaterThan(0), "Rendered " + key);
                Assert.That(sample.GetProperty(key).GetDouble(), Is.EqualTo(resting.GetProperty(key).GetDouble()).Within(1), "Touch changed " + key);
            }
            foreach (var key in new[] { "itemTransform", "itemScale", "tileTransform", "tileScale" })
                Assert.That(sample.GetProperty(key).GetString(), Is.EqualTo("none"), key);
            Assert.That(sample.GetProperty("viewportScale").GetDouble(), Is.EqualTo(resting.GetProperty("viewportScale").GetDouble()).Within(0.01));
        });
    }

    private static Task<JsonElement> MeasureViewportAsync(IPage page) => page.EvaluateAsync<JsonElement>("""
        () => {
            const v = visualViewport, top = v?.offsetTop ?? 0, height = v?.height ?? innerHeight;
            const dock = document.querySelector('.pos-bottom-nav'), content = document.querySelector('.ui-app-content-frame');
            const dr = dock?.getBoundingClientRect(), cr = content?.getBoundingClientRect();
            const input = document.querySelector('input[placeholder="Tìm kiếm sản phẩm..."]');
            const ir = input?.getBoundingClientRect();
            const probe = document.createElement('div');
            probe.style.cssText = 'position:absolute;visibility:hidden;pointer-events:none;padding-bottom:env(safe-area-inset-bottom,0px)';
            document.body.append(probe);
            const safeBottom = parseFloat(getComputedStyle(probe).paddingBottom); probe.remove();
            const rect = r => r ? {top:r.top,bottom:r.bottom,width:r.width,height:r.height} : null;
            return { innerHeight, viewportHeight:height, viewportOffsetTop:top, viewportScale:v?.scale ?? 1,
                searchFocused:document.activeElement === input, input:rect(ir), dock:rect(dr), content:rect(cr),
                safeAreaBottom:safeBottom, dockPaddingBottom:dock ? parseFloat(getComputedStyle(dock).paddingBottom) : null,
                dockPosition:dock ? getComputedStyle(dock).position : null,
                dockInViewport:!!dr && dr.height > 0 && dr.top >= top - 1 && dr.bottom <= top + height + 1,
                contentAboveDock:!!cr && !!dr && cr.bottom <= dr.top + 1,
                horizontalOverflow:document.documentElement.scrollWidth > innerWidth + 1 };
        }
        """);
}
