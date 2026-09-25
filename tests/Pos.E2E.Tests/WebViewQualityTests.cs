using System.Text.Json;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable, Category("WebView")]
public sealed class WebViewQualityTests
{
    // These are surface audits, NOT feature-flow coverage. Each test launches an isolated app.
    public static IEnumerable<TestCaseData> Surfaces()
    {
        var surfaces = new (string Name, string? Mode, string Route, string Ready)[]
        {
            ("setup", null, "/setup", "#display-name"),
            ("login", "anonymous", "/login", "#password"),
            ("open-shift", "authenticated", "/open-shift", "#opening-cash"),
            ("sales", "open-shift", "/", "input[placeholder='Tìm kiếm sản phẩm...']"),
            ("open-bills", "open-shift", "/bills", "h1"),
            ("reservations", "open-shift", "/reservations", "h1"),
            ("self-orders", "open-shift", "/self-orders", "h1"),
            ("waiter-devices", "open-shift", "/waiter-devices", "h1"),
            ("online-orders", "open-shift", "/online-orders", "h1"),
            ("kitchen", "open-shift", "/kitchen", "h1"),
            ("orders", "open-shift", "/orders", "h1"),
            ("history", "open-shift", "/history", "h1"),
            ("cash-ledger", "open-shift", "/cash-ledger", "h1"),
            ("financial-corrections", "open-shift", "/financial-corrections", "h1"),
            ("report", "open-shift", "/reports/daily", "h1"),
            ("promotions", "open-shift", "/promotions", "h1"),
            ("menu", "open-shift", "/menu-management", "h1"),
            ("inventory", "open-shift", "/inventory", "h1"),
            ("settings", "open-shift", "/settings", "h1"),
            ("hardware-support", "open-shift", "/hardware-support", "h1"),
            ("payment-reconciliation", "open-shift", "/payment-reconciliation", "h1"),
        ("workforce", "open-shift", "/workforce", "h1"),
            ("einvoices", "open-shift", "/einvoices", "h1"),
            ("data-protection", "open-shift", "/data-protection", "h1"),
            ("users", "open-shift", "/users", "h1"),
            ("close-shift", "open-shift", "/close-shift", "h1"),
            ("access-denied", "open-shift", "/access-denied", "[data-slot='empty-title']"),
            ("not-found", "open-shift", "/not-found", "[data-slot='empty-title']")
        };
        foreach (var surface in surfaces)
        foreach (var width in new[] { 1440, 1024, 390, 320 })
            yield return new TestCaseData(surface.Mode, surface.Route, surface.Ready, width)
                .SetName($"Surface_{surface.Name}_{width}");
    }

    [TestCaseSource(nameof(Surfaces)), Category("Accessibility"), Category("DesignSystem")]
    public async Task Surface_audit(string? mode, string route, string ready, int width)
    {
        var initialRoute = route == "/inventory" ? "/settings" : route;
        await using var app = await WebViewApp.StartAsync(mode, initialRoute);
        var page = app.Page;
        await page.SetViewportSizeAsync(width, 900);
        if (route == "/inventory")
        {
            await page.GetByRole(AriaRole.Switch, new() { Name = "Bật kho nguyên liệu", Exact = true }).CheckAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Lưu tính năng", Exact = true }).ClickAsync();
            await page.WaitForTimeoutAsync(500);
            await page.EvaluateAsync("route => Blazor.navigateTo(route)", route);
        }
        await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(route) + "$"));
        try { await page.Locator(ready).First.WaitForAsync(); }
        catch
        {
            Directory.CreateDirectory(app.ArtifactDirectory);
            var diagnostics = await page.Locator(ready).First.EvaluateAsync<string>("""
                el => JSON.stringify([el, ...document.querySelectorAll('[data-slot^="sidebar"]'), ...(() => { const a = []; for (let p = el.parentElement; p; p = p.parentElement) a.push(p); return a; })()].map(e => {
                    const s = getComputedStyle(e), r = e.getBoundingClientRect();
                    return { tag: e.tagName, cls: e.className, display: s.display, visibility: s.visibility, width: r.width, height: r.height, overflow: s.overflow, contentVisibility: s.contentVisibility };
                }), null, 2)
                """);
            var path = Path.Combine(app.ArtifactDirectory, "readiness.json");
            await File.WriteAllTextAsync(path, diagnostics);
            TestContext.AddTestAttachment(path);
            await app.CaptureAsync("surface-not-visible");
            throw;
        }
        await page.EvaluateAsync("async () => { await document.fonts.ready; }");
        await app.CaptureAsync("surface");

        // WebView2 cannot create browser tabs for axe's isolated aggregation.
        // Legacy aggregation scans this page; cross-origin frames remain manual coverage.
#pragma warning disable CS0618 // WebView2 has no NewPage; see the compatibility note above.
        var axe = await page.RunAxeLegacy();
#pragma warning restore CS0618
        var directory = app.ArtifactDirectory;
        var report = Path.Combine(directory, "axe.json");
        await File.WriteAllTextAsync(report, JsonSerializer.Serialize(axe, new JsonSerializerOptions { WriteIndented = true }));
        TestContext.AddTestAttachment(report);

        var styles = await page.EvaluateAsync<JsonElement>("""
            () => {
                const visible = e => e.checkVisibility() && e.getBoundingClientRect().width > 0;
                const elements = [...document.querySelectorAll('h1,h2,h3,label,input,button,[data-slot="card"],[data-slot="card-title"],[data-slot="card-description"],[data-slot="card-content"],[data-slot="item-title"],[data-slot="item-description"],[data-slot="dialog-content"]')].filter(visible);
                const problems = [];
                const firstFamily = font => font.split(',')[0].trim().replace(/["']/g, '');
                const loadedFamilies = [...document.fonts].filter(f => f.status === 'loaded').map(f => firstFamily(f.family));
                const tokenColor = (e, token) => {
                    const probe = document.createElement('span');
                    probe.style.color = `var(${token})`;
                    e.append(probe);
                    const color = getComputedStyle(probe).color;
                    probe.remove();
                    return color;
                };
                for (const e of elements) {
                    const s = getComputedStyle(e);
                    const family = firstFamily(s.fontFamily);
                    if (!['monospace','ui-monospace'].includes(family) && !loadedFamilies.includes(family))
                        problems.push(`Font not loaded: ${family} on ${e.tagName}#${e.id}`);
                    if (['card','dialog-content'].includes(e.dataset.slot)) {
                        const expected = tokenColor(e, '--card');
                        if (s.backgroundColor !== expected) problems.push(`${e.dataset.slot} background ${s.backgroundColor}, expected ${expected}`);
                    }
                    if (['field-label','label'].includes(e.dataset.slot)) {
                        const expected = tokenColor(e, '--foreground');
                        if (s.fontSize !== '12px' || s.fontWeight !== '500' || s.color !== expected)
                            problems.push(`${e.dataset.slot} typography ${s.fontSize}/${s.fontWeight}/${s.color}, expected 12px/500/${expected}`);
                    }
                    if (['card-title','item-title'].includes(e.dataset.slot) && !(e.dataset.slot === 'card-title' && e.getAttribute('aria-level') === '1')) {
                        const expected = tokenColor(e, '--card-foreground');
                        if (s.fontSize !== '14px' || s.fontWeight !== '600' || (e.dataset.slot === 'card-title' && s.color !== expected))
                            problems.push(`${e.dataset.slot} typography ${s.fontSize}/${s.fontWeight}/${s.color}, expected 14px/600${e.dataset.slot === 'card-title' ? '/' + expected : ''}`);
                    }
                    if (['card-description','item-description'].includes(e.dataset.slot)) {
                        const expected = tokenColor(e, '--muted-foreground');
                        if (s.fontSize !== '12px' || s.fontWeight !== '400' || (e.dataset.slot === 'card-description' && s.color !== expected))
                            problems.push(`${e.dataset.slot} typography ${s.fontSize}/${s.fontWeight}/${s.color}, expected 12px/400${e.dataset.slot === 'card-description' ? '/' + expected : ''}`);
                    }
                }
                const pageHeader = document.querySelector('[data-slot="page-header"]');
                const pageTitle = pageHeader?.querySelector('h1');
                const pageHeaderStyle = pageHeader ? getComputedStyle(pageHeader) : null;
                const expectedHeaderBackground = pageHeader ? tokenColor(pageHeader, '--card') : null;
                return {
                    problems: [...new Set(problems)],
                    overflow: document.documentElement.scrollWidth > innerWidth + 1,
                    pageHeader: pageHeader ? {
                        background: pageHeaderStyle.backgroundColor,
                        expectedBackground: expectedHeaderBackground,
                        borderBottomWidth: parseFloat(pageHeaderStyle.borderBottomWidth),
                        paddingTop: pageHeaderStyle.paddingTop,
                        paddingBottom: pageHeaderStyle.paddingBottom,
                        paddingLeft: pageHeaderStyle.paddingLeft,
                        paddingRight: pageHeaderStyle.paddingRight,
                        titleFontSize: pageTitle ? getComputedStyle(pageTitle).fontSize : null
                    } : null,
                    fonts: [...document.fonts].map(f => ({family:f.family,status:f.status})),
                    elements: elements.map(e => {
                        const s = getComputedStyle(e);
                        return { tag:e.tagName, slot:e.dataset.slot, text:(e.textContent || e.getAttribute('aria-label') || '').trim().slice(0,100),
                            font:s.fontFamily, size:s.fontSize, weight:s.fontWeight, lineHeight:s.lineHeight,
                            color:s.color, background:s.backgroundColor, radius:s.borderRadius, shadow:s.boxShadow };
                    })
                };
            }
            """);
        var styleReport = Path.Combine(directory, "computed-styles.json");
        await File.WriteAllTextAsync(styleReport, JsonSerializer.Serialize(styles, new JsonSerializerOptions { WriteIndented = true }));
        TestContext.AddTestAttachment(styleReport);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(axe.Violations.Select(v => v.Id), Is.Empty, "See axe.json for affected nodes. Incomplete rules require manual review.");
            Assert.That(styles.GetProperty("problems").EnumerateArray().Select(p => p.GetString()), Is.Empty, "See computed-styles.json.");
            Assert.That(styles.GetProperty("overflow").GetBoolean(), Is.False, "Page-level horizontal overflow.");
            Assert.That(await page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
            Assert.That(styles.GetProperty("elements").GetArrayLength(), Is.GreaterThan(0));
            if (ready == "h1")
            {
                var header = styles.GetProperty("pageHeader");
                Assert.That(header.ValueKind, Is.EqualTo(JsonValueKind.Object), "Operational route must use PosPageHeader.");
                if (header.ValueKind == JsonValueKind.Object)
                {
                    Assert.That(header.GetProperty("background").GetString(), Is.EqualTo(header.GetProperty("expectedBackground").GetString()), "Page header must use the shared white/card surface.");
                    Assert.That(header.GetProperty("borderBottomWidth").GetDouble(), Is.InRange(0.5d, 1d), "A one-device-pixel divider may be reported as a fractional CSS pixel at native DPI scaling.");
                    Assert.That(header.GetProperty("paddingTop").GetString(), Is.EqualTo("20px"));
                    Assert.That(header.GetProperty("paddingBottom").GetString(), Is.EqualTo("20px"));
                    Assert.That(header.GetProperty("paddingLeft").GetString(), Is.EqualTo(width < 640 ? "16px" : "24px"));
                    Assert.That(header.GetProperty("paddingRight").GetString(), Is.EqualTo(width < 640 ? "16px" : "24px"));
                }
            }
        }
    }

    [Test, Category("Functional")]
    public async Task First_run_setup_login_and_open_shift_via_real_forms()
    {
        await using var app = await WebViewApp.StartAsync();
        var page = app.Page;
        try
        {
            await page.Locator("#display-name").FillAsync("Quản trị E2E");
            await page.Locator("#username").FillAsync("admin-e2e");
            await page.Locator("#password").FillAsync("E2e-secure-123!");
            await page.Locator("#confirm-password").FillAsync("E2e-secure-123!");
            await page.GetByRole(AriaRole.Button, new() { Name = "Tạo tài khoản quản trị", Exact = true }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login\\?returnUrl=%2Fstore-setup$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

            // US00-01: a clean profile opens setup, while a full process restart after creating
            // the first user must open login rather than returning to setup.
            await app.RestartAsync();
            page = app.Page;
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login(?:\\?|$)"));
            await page.Locator("#username").FillAsync("admin-e2e");
            await page.Locator("#password").FillAsync("E2e-secure-123!");
            await page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/open-shift$"));
            await page.GetByRole(AriaRole.Radio, new() { Name = "Ca sáng" }).ClickAsync();
            await page.Locator("#opening-cash").FillAsync("1000000");
            await page.GetByRole(AriaRole.Button, new() { Name = "Bắt đầu ca", Exact = true }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/store-setup$"));
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Thiết lập cửa hàng từng bước" })).ToBeVisibleAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Vào bán hàng", Exact = true }).ClickAsync();
            await Expect(page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
            await Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        }
        finally { await app.CaptureAsync("authentication-flow"); }
    }
}
