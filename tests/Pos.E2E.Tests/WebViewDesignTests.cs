using System.Text.Json;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, Category("DesignSystem"), Category("Accessibility")]
public sealed class WebViewDesignTests : WebViewFeatureFixture
{
    [TestCase(1440)][TestCase(1024)][TestCase(390)][TestCase(320)]
    public async Task Setup_compact_form_default_and_error_design(int width)
    {
        await Start(null, "/setup");
        await Page.SetViewportSizeAsync(width, 700);
        await Expect(Page.Locator("#display-name")).ToBeVisibleAsync();
        await Audit("setup-default");
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Audit("setup-error");
    }

    [TestCase(1440, "Tiền mặt")][TestCase(1024, "Tiền mặt")]
    [TestCase(390, "Tiền mặt")][TestCase(320, "Tiền mặt")]
    [TestCase(1440, "Thẻ")][TestCase(390, "Thẻ")]
    public async Task Checkout_method_states_obey_design_contract(int width, string method)
    {
        await ArrangeCheckout();
        await Page.SetViewportSizeAsync(width, 900);
        await Button(method).ClickAsync();
        await Audit("initial");
        await Button(method).HoverAsync();
        await Audit("selected-hover");
        await Button(method).FocusAsync();
        if (method == "Tiền mặt")
        {
            await Button("1").ClickAsync();
            for (var i = 0; i < 3; i++) await Button("000").ClickAsync();
            await Expect(Page.GetByText("1.000.000.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
            await Button("9").HoverAsync();
        }
        else
        {
            if (method == "Kết hợp")
            {
                await Page.Locator("#cash-allocation").FillAsync("20000");
                await Page.Locator("#split-tendered").FillAsync("50000");
            }
            await Page.Locator(method == "Kết hợp" ? "#split-reference" : "#payment-reference").FillAsync("REF-UI-123");
            await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        }
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await Audit("ready");
        await Button("Xác nhận thanh toán").ScrollIntoViewIfNeededAsync();
        Assert.That(await Button("Xác nhận thanh toán").EvaluateAsync<bool>("e => { const r=e.getBoundingClientRect(); return document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)?.closest('button')===e; }"), Is.True, "Payment action must not be obscured.");
    }

    [TestCase(1440)][TestCase(390)]
    public async Task Checkout_dynamic_qr_pending_unknown_and_error_design(int width)
    {
        await StartWithEnvironment("/menu-management", new Dictionary<string, string> { ["POS_E2E_PAYOS"] = "unavailable", ["POS_SPLIT_CASH_QR_ENABLED"] = "1" });
        await Navigate("/menu-management");
        await CreateProduct();
        await new SqliteSettingsStore(Path.Combine(App.DataDirectory, "pos.db3")).SetPaymentSettingsAsync(new PaymentSettings(
            QrEnabled: true, SplitCashQrEnabled: true, QrProvider: "PayOS",
            ProviderBankAccountId: "e2e-client",
            ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        await Page.SetViewportSizeAsync(width, 900);
        await Button("Kết hợp").ClickAsync();
        await Page.Locator("#cash-allocation").FillAsync("20000");
        await Page.Locator("#split-tendered").FillAsync("50000");
        await Button("Tạo QR phần còn lại").ClickAsync();
        await Expect(Button("Tạo QR phần còn lại")).ToBeDisabledAsync();
        await Audit("qr-pending");
        await Button("Kiểm tra lại").ClickAsync();
        await Expect(Page.GetByText("PayOS E2E tạm thời không khả dụng.")).ToBeVisibleAsync();
        await Audit("qr-unknown");
        await Page.Locator("#cash-allocation").FillAsync("30000");
        await Expect(Page.Locator("#split-reference")).ToHaveCountAsync(0);
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Audit("qr-stale-blocked");
    }

    [TestCase(1440)][TestCase(390)]
    public async Task Checkout_long_vietnamese_line_and_note_do_not_clip_summary(int width)
    {
        var name = "Trà ô long hương hoa nhài thượng hạng ít đường thêm sữa tươi nguyên chất E2E";
        await Start();
        await CreateProduct(name);
        await Navigate("/");
        await AddToCart("Không đá; giao cho khách Nguyễn Thị Hồng ở tầng hai, giữ riêng phần sữa.", name);
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        await Page.SetViewportSizeAsync(width, 900);
        await Button("Ghi chú").ClickAsync();
        await Page.Locator("#checkout-note").FillAsync("Giao tầng hai, không đá");
        await Button(Dialog("checkout-order-note"), "Lưu ghi chú").ClickAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("Giao tầng hai, không đá");
        await Audit("long-line");
        var title = Page.Locator("aside [data-slot='item-title']");
        Assert.That(await title.EvaluateAsync<bool>("e => e.scrollHeight <= e.clientHeight+1 && e.scrollWidth <= e.clientWidth+1"), Is.True, "Summary must show the full product name.");
    }

    [TestCase(1440)][TestCase(390)]
    public async Task Setup_field_and_heading_match_product_editor_reference(int width)
    {
        await Start(null, "/setup");
        await Page.SetViewportSizeAsync(width, 900);
        await Expect(Page.Locator("#display-name")).ToBeVisibleAsync();
        var setupLabel = await Metrics(Page.Locator("label[for='display-name']"));
        var setupInput = await Metrics(Page.Locator("#display-name"));
        var setupTitle = await Metrics(Page.GetByRole(AriaRole.Heading, new() { Level = 1 }));
        await App.CaptureAsync("setup-reference");
        await App.DisposeAsync();
        App = null!;
        await Start();
        await Page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeVisibleAsync();
        await Page.SetViewportSizeAsync(width, 900);
        var editorLabel = await Metrics(Page.Locator("label[for='product-name']"));
        var editorInput = await Metrics(Page.Locator("#product-name"));
        var editorTitle = await Metrics(Dialog("menu-product-editor").Locator("[data-slot='dialog-title']"));
        await App.CaptureAsync("editor-reference");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(setupLabel, Is.EqualTo(editorLabel), "Equivalent labels must share font/size/line-height.");
            Assert.That(setupInput, Is.EqualTo(editorInput), "Equivalent inputs must share typography.");
            Assert.That(setupTitle, Is.EqualTo(editorTitle), "Setup title must follow the editor display title.");
        }
    }

    [TestCase(639)][TestCase(640)][TestCase(1440)]
    public async Task Operational_title_and_brand_fonts_are_stable_across_breakpoint(int width)
    {
        await Start();
        await Navigate("/menu-management");
        await Page.SetViewportSizeAsync(width, 900);
        var title = Page.Locator(".ui-page-title");
        await Expect(title).ToHaveTextAsync("Quản lý món");
        await Page.EvaluateAsync("async () => { await document.fonts.ready; }");
        var metrics = await title.EvaluateAsync<JsonElement>("""
            e => {
                const title = getComputedStyle(e), body = getComputedStyle(document.body);
                const firstFamily = value => value.split(',')[0].trim().replace(/^[\"']|[\"']$/g, '');
                const loaded = [...document.fonts].filter(f => f.status === 'loaded')
                    .map(f => ({family:firstFamily(f.family), weight:f.weight, style:f.style}));
                return { titleFamily: firstFamily(title.fontFamily), titleSize: title.fontSize,
                    titleWeight: title.fontWeight, titleLineHeight: title.lineHeight,
                    bodyFamily: firstFamily(body.fontFamily), loaded };
            }
            """);
        Assert.Multiple(() =>
        {
            Assert.That(metrics.GetProperty("titleFamily").GetString(), Is.EqualTo("EB Garamond"));
            Assert.That(metrics.GetProperty("titleSize").GetString(), Is.EqualTo("20px"));
            Assert.That(metrics.GetProperty("titleWeight").GetString(), Is.EqualTo("700"));
            Assert.That(metrics.GetProperty("titleLineHeight").GetString(), Is.EqualTo("28px"));
            Assert.That(metrics.GetProperty("bodyFamily").GetString(), Is.EqualTo("Manrope"));
            var loaded = metrics.GetProperty("loaded").EnumerateArray()
                .Select(face => new
                {
                    Family = face.GetProperty("family").GetString(),
                    Weight = face.GetProperty("weight").GetString(),
                    Style = face.GetProperty("style").GetString()
                }).ToArray();
            Assert.That(loaded.Any(face => face.Family == "Manrope" && face.Weight == "400" && face.Style == "normal"), Is.True,
                "The runtime sans family must load its regular face.");
            Assert.That(loaded.Any(face => face.Family == "EB Garamond" && face.Weight == "700" && face.Style == "normal"), Is.True,
                "The display title must load the exact bold face it requests.");
        });
    }

    [Test]
    public async Task Archived_category_stays_visible_and_can_be_restored()
    {
        await Start();
        await CreateProduct();

        await Button("Lưu trữ danh mục Trà E2E").ClickAsync();
        var restore = Page.Locator("button[aria-label='Khôi phục danh mục Trà E2E']");
        await Expect(restore).ToHaveCountAsync(1);
        await Expect(restore).ToBeVisibleAsync();
        await restore.ClickAsync();

        var archive = Page.Locator("button[aria-label='Lưu trữ danh mục Trà E2E']");
        await Expect(archive).ToHaveCountAsync(1);
        await Expect(archive).ToBeVisibleAsync();
    }

    [Test]
    public async Task Selected_product_category_is_saved_without_reselection_error()
    {
        await Start();
        await CreateProduct("Trà chọn danh mục E2E", "35000");
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Sửa món Trà chọn danh mục E2E", Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Standalone_field_errors_and_alert_descriptions_use_compact_feedback_type()
    {
        await Start(null, "/setup");
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        var feedback = await Page.EvaluateAsync<string[]>("""
            () => {
                const alert = document.querySelector('[data-slot="alert-description"]');
                const fieldError = document.createElement('div');
                fieldError.dataset.slot = 'field-error';
                fieldError.className = 'text-control font-normal text-destructive';
                document.body.append(fieldError);
                return [getComputedStyle(alert).fontSize, getComputedStyle(fieldError).fontSize,
                        String(!!fieldError.closest('dialog,[data-slot="dialog-content"],.ui-form-surface'))];
            }
            """);
        Assert.That(feedback, Is.EqualTo(new[] { "12px", "12px", "false" }));
    }

    [Test]
    public async Task Menu_editor_errors_are_attached_to_and_highlight_the_specific_fields()
    {
        await Start();
        await Page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
        var dialog = Dialog("menu-product-editor");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Thêm món", Exact = true }).ClickAsync();

        foreach (var selector in new[] { "#product-name", "#product-price", "button[aria-label='Chọn danh mục món']" })
        {
            var control = dialog.Locator(selector);
            await Expect(control).ToHaveAttributeAsync("aria-invalid", "true");
            Assert.That(await control.EvaluateAsync<bool>("e => e.closest('[data-slot=field]')?.dataset.invalid === 'true'"), Is.True);
            Assert.That(await control.EvaluateAsync<bool>("e => !!e.closest('[data-slot=field]')?.querySelector('[data-slot=field-error]')"), Is.True);
        }
        var errors = dialog.Locator("[data-slot='field-error']");
        Assert.That(await errors.CountAsync(), Is.EqualTo(3));
        var renderedErrorSizes = await errors.EvaluateAllAsync<string[]>("elements => elements.map(element => getComputedStyle(element).fontSize)");
        Assert.That(renderedErrorSizes, Is.EqualTo(new[] { "12px", "12px", "12px" }));
    }

    private static Task<string> Metrics(ILocator element) => element.EvaluateAsync<string>("e => { const s=getComputedStyle(e); return JSON.stringify([s.fontFamily,s.fontSize,s.fontWeight,s.lineHeight]); }");

    private async Task Audit(string state)
    {
        await Page.EvaluateAsync("async () => { await document.fonts.ready; }");
        await App.CaptureAsync(state);
#pragma warning disable CS0618 // WebView2 does not support axe aggregation tabs; cross-origin frames need manual review.
        var axe = await Page.RunAxeLegacy();
#pragma warning restore CS0618
        var styles = await Page.EvaluateAsync<JsonElement>("""
            () => {
                const problems = [], samples = [];
                const visible = e => e.checkVisibility() && e.getBoundingClientRect().width > 0;
                const first = f => f.split(',')[0].trim().replace(/["']/g, '');
                const loaded = [...document.fonts].filter(f => f.status === 'loaded').map(f => first(f.family));
                const genericFamilies = new Set(['system-ui','sans-serif','serif','monospace','cursive','fantasy','ui-sans-serif','ui-serif','ui-monospace']);
                for (const e of [...document.querySelectorAll('h1,[role="heading"][aria-level="1"],label,input,button,[data-slot="field-description"],[data-slot="card-description"],.ui-amount')].filter(visible)) {
                    const s = getComputedStyle(e), r = e.getBoundingClientRect(), size = parseFloat(s.fontSize);
                    const name = `${e.tagName}#${e.id} ${(e.textContent || '').trim().slice(0,55)}`;
                    samples.push({name,size,font:s.fontFamily,color:s.color,background:s.backgroundColor,width:r.width,height:r.height,padding:s.padding,lineHeight:s.lineHeight});
                    if (!genericFamilies.has(first(s.fontFamily)) && !loaded.includes(first(s.fontFamily))) problems.push(`${name}: font not loaded`);
                    if (e.matches('h1,[role="heading"][aria-level="1"]') && (size > 20 || size < 18)) problems.push(`${name}: page title must be 18–20px, got ${size}`);
                    if (e.matches('label,[data-slot="field-description"],[data-slot="card-description"]') && size > 13) problems.push(`${name}: compact label/helper max 13px, got ${size}`);
                    if (e.matches('input:not([type="checkbox"]):not([type="radio"])') && size > 14) problems.push(`${name}: compact input max 14px, got ${size}`);
                    if (e.matches('button') && (r.height < 24 || r.width < 24)) problems.push(`${name}: target below 24px`);
                    if (e.matches('button') && size > 16) problems.push(`${name}: oversized button text ${size}`);
                    if (e.scrollWidth > e.clientWidth + 2 && !e.matches('input')) problems.push(`${name}: clipped/overflowing text`);
                    if (r.right > innerWidth + 1 || r.left < -1) problems.push(`${name}: outside viewport horizontally`);
                }
                for (const e of document.querySelectorAll('.ui-page-body,.ui-panel')) {
                    const s = getComputedStyle(e);
                    for (const edge of ['paddingTop','paddingRight','paddingBottom','paddingLeft'])
                        if (parseFloat(s[edge]) < 12 || parseFloat(s[edge]) > 20) problems.push(`${e.className}: ${edge} outside 12–20px`);
                }
                const fonts = { status: document.fonts.status,
                    faces: [...document.fonts].map(f => ({family: first(f.family), status: f.status, weight: f.weight, style: f.style})),
                    resources: performance.getEntriesByType('resource').filter(r => /fonts|woff2?/i.test(r.name)).map(r => ({name: new URL(r.name).pathname, duration: Math.round(r.duration), transferSize: r.transferSize})) };
                return {problems,samples,fonts,overflow:document.documentElement.scrollWidth > innerWidth+1};
            }
            """);
        foreach (var (suffix, value) in new[] { ("axe", JsonSerializer.Serialize(axe)), ("styles", styles.GetRawText()) })
        {
            var path = Path.Combine(App.ArtifactDirectory, $"{state}-{suffix}.json");
            await File.WriteAllTextAsync(path, value);
            TestContext.AddTestAttachment(path);
        }
        using (Assert.EnterMultipleScope())
        {
            Assert.That(axe.Violations.Select(v => v.Id), Is.Empty, $"{state}: see axe JSON (incomplete rules need manual review).");
            Assert.That(styles.GetProperty("problems").EnumerateArray().Select(p => p.GetString()), Is.Empty, $"{state}: design contract violations");
            Assert.That(styles.GetProperty("overflow").GetBoolean(), Is.False, "Horizontal page overflow");
        }
    }
}
