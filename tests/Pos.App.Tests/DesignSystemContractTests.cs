using System.Text.RegularExpressions;

namespace Pos.App.Tests;

public sealed partial class DesignSystemContractTests
{
    [Fact]
    public void Windows_debug_devtools_enable_native_shortcuts_without_auto_opening()
    {
        var source = File.ReadAllText(RepositoryPath("src/Pos.App/MainPage.xaml.cs"));
        var start = source.IndexOf("#if DEBUG && WINDOWS", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var end = source.IndexOf("#endif", start, StringComparison.Ordinal);
        var debugBlock = source[start..end];
        Assert.Contains("BlazorWebViewInitialized", debugBlock);
        Assert.Contains("Settings.AreDevToolsEnabled = true;", debugBlock);
        Assert.Contains("Settings.AreBrowserAcceleratorKeysEnabled = true;", debugBlock);
        var optIn = debugBlock.IndexOf("Contains(\"--open-devtools\"", StringComparison.Ordinal);
        Assert.True(optIn >= 0);
        Assert.DoesNotContain("OpenDevToolsWindow", debugBlock[..optIn]);
        Assert.Contains("NavigationCompleted", debugBlock[optIn..]);
        Assert.Contains("DispatcherQueue.TryEnqueue(() => core.OpenDevToolsWindow())", debugBlock[optIn..]);
        Assert.DoesNotContain("WEBVIEW_DIAGNOSTIC", source);
        Assert.DoesNotContain("console.error", source);
        Assert.DoesNotContain("AreDevToolsEnabled", source.Remove(start, end - start));
    }

    [Fact]
    public void Razor_components_do_not_use_drop_shadow_tokens()
    {
        var violations = RazorFiles()
            .SelectMany(path => ShadowTokenRegex().Matches(File.ReadAllText(path))
                .Where(match => match.Value != "shadow-none")
                .Select(match => $"{Relative(path)} uses '{match.Value}'. Use flat surfaces with shadow-none."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void App_ui_does_not_define_raw_hex_colors_outside_brand_tokens()
    {
        var allowed = Path.GetFullPath(RepositoryPath("src/Pos.App/wwwroot/brand.css"));
        var files = Directory.EnumerateFiles(RepositoryPath("src/Pos.App"), "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .Where(path => Path.GetFullPath(path) != allowed)
            .Where(path => !IsCompiledStylesheet(Path.GetFileName(path)))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

        var violations = files
            .SelectMany(path => HexColorRegex().Matches(File.ReadAllText(path))
                .Select(match => $"{Relative(path)} contains raw color '{match.Value}'. Add/use a token in brand.css instead."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Secondary_actions_remain_distinct_from_disabled_actions_across_all_screens()
    {
        var brand = File.ReadAllText(RepositoryPath("src/Pos.App/wwwroot/brand.css"));
        var density = File.ReadAllText(RepositoryPath("src/Pos.App/wwwroot/compact.css"));
        Assert.Contains("[data-slot=\"button\"][data-variant=\"secondary\"]:not(:disabled)", brand);
        Assert.Contains("background-color: var(--terracotta-200);", brand);
        Assert.Contains("html[data-density=\"compact\"] [data-slot=\"button\"]:disabled", density);
        Assert.Contains("background-color: var(--muted);", density);
        Assert.DoesNotContain(".ui-form-surface [data-slot=\"button\"]:disabled", density);
    }

    [Fact]
    public void Menu_pagination_has_no_orphan_chevron_outside_navigation_buttons()
    {
        var source = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/MenuManagement.razor"));
        Assert.Contains("OnClick=\"PreviousPage\"><Icon Name=\"chevron-left\" />Trước</Button>", source);
        Assert.Contains("OnClick=\"NextPage\"><Icon Name=\"chevron-right\" />Sau</Button>", source);
        var footer = source[source.IndexOf("<footer class=", StringComparison.Ordinal)..];
        var pagination = Regex.Match(footer, "<ButtonGroup>(.*?)</ButtonGroup>", RegexOptions.Singleline);
        Assert.True(pagination.Success);
        Assert.Single(Regex.Matches(pagination.Value, "<Icon Name=\"chevron-left\" />").Cast<Match>());
        Assert.Single(Regex.Matches(pagination.Value, "<Icon Name=\"chevron-right\" />").Cast<Match>());
    }

    [Fact]
    public void Page_button_groups_do_not_render_orphan_icons()
    {
        var violations = Directory.EnumerateFiles(RepositoryPath("src/Pos.App/Components/Pages"), "*.razor", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"<ButtonGroup\b[^>]*>\s*<Icon\b|<Icon\b[^>]*?/>\s*<Button\b", RegexOptions.Singleline)
                .Select(match => $"{Relative(path)} has an icon outside its action: {match.Value}"))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void All_paginated_pages_keep_one_chevron_inside_each_navigation_button()
    {
        foreach (var page in new[] { "MenuManagement", "CustomerManagement", "DiningManagement", "Orders", "TransactionHistory" })
        {
            var source = File.ReadAllText(RepositoryPath($"src/Pos.App/Components/Pages/{page}.razor"));
            var group = Regex.Matches(source, @"<ButtonGroup\b[^>]*>.*?</ButtonGroup>", RegexOptions.Singleline)
                .Cast<Match>().Single(match => match.Value.Contains("OnClick=\"Previous", StringComparison.Ordinal));
            Assert.Single(Regex.Matches(group.Value, "<Icon Name=\"chevron-left\" />").Cast<Match>());
            Assert.Single(Regex.Matches(group.Value, "<Icon Name=\"chevron-right\" />").Cast<Match>());
            Assert.Matches("OnClick=\"Previous[^\"]*\"[^>]*><Icon Name=\"chevron-left\" />Trước</Button>", group.Value);
            Assert.Matches("OnClick=\"Next[^\"]*\"[^>]*><Icon Name=\"chevron-right\" />Sau</Button>", group.Value);
        }
    }

    [Fact]
    public void Operational_routes_use_the_shared_page_header_and_shell()
    {
        var dedicatedLayoutPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AccessDenied.razor", "Checkout.razor", "ConnectServer.razor", "Login.razor", "Logout.razor",
            "NotFound.razor", "OpenShift.razor", "OrderScreen.razor", "Setup.razor"
        };
        var pages = Directory.EnumerateFiles(RepositoryPath("src/Pos.App/Components/Pages"), "*.razor", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("@page ", StringComparison.Ordinal))
            .Where(path => !dedicatedLayoutPages.Contains(Path.GetFileName(path)));

        var violations = pages.SelectMany(path =>
        {
            var source = File.ReadAllText(path);
            var issues = new List<string>();
            if (!source.Contains("<PosPageHeader ", StringComparison.Ordinal)) issues.Add("must render PosPageHeader");
            if (!source.Contains("ui-page-shell", StringComparison.Ordinal)) issues.Add("must use ui-page-shell");
            if (!Regex.IsMatch(source, "ui-page-scroll(?=[^>]*role=\\\"region\\\")(?=[^>]*tabindex=\\\"0\\\")(?=[^>]*aria-label=\\\"[^\\\"]+\\\")[^>]*", RegexOptions.Singleline)) issues.Add("must expose its named scroll region to keyboard and assistive technology");
            if (!source.Contains("ui-page-content", StringComparison.Ordinal)) issues.Add("must use ui-page-content");
            if (H1ClassRegex().IsMatch(source)) issues.Add("must not recreate a page h1 outside PosPageHeader");
            return issues.Select(issue => $"{Relative(path)} {issue}.");
        }).ToList();

        var header = File.ReadAllText(RepositoryPath("src/Pos.App/Components/PosPageHeader.razor"));
        var theme = File.ReadAllText(RepositoryPath("src/Pos.App/Styles/app.tailwind.css"));
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
        Assert.Contains("data-slot=\"page-header\"", header);
        Assert.Contains("ui-page-title", header);
        // 2026-10-07 phone-density pass: the shared header/content keep one definition for every
        // operational route but spend less height below sm, so a 684px phone viewport shows content.
        Assert.Contains(".ui-page-header { @apply shrink-0 border-b border-border bg-card px-4 py-4 sm:px-6 sm:py-5; }", theme);
        Assert.Contains(".ui-page-content { @apply mx-auto flex w-full max-w-7xl flex-col gap-4 px-4 py-4 sm:gap-5 sm:px-6 sm:py-5; }", theme);
    }

    [Fact]
    public void App_ui_does_not_expose_internal_story_identifiers()
    {
        var violations = RazorFiles()
            .SelectMany(path => StoryIdentifierRegex().Matches(File.ReadAllText(path))
                .Select(match => $"{Relative(path)} exposes internal identifier '{match.Value}'. Use operator-facing product language."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void App_pages_use_shared_date_picker_instead_of_native_date_controls_or_direct_calendars()
    {
        var violations = RazorFiles()
            .Where(path => Path.GetFileName(path) != "PosDatePicker.razor")
            .SelectMany(path => NativeDateOrCalendarRegex().Matches(File.ReadAllText(path))
                .Select(match => $"{Relative(path)} uses '{match.Value}'. Use PosDatePicker so styling and Blazor binding stay consistent."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Select_is_reserved_for_approved_short_static_enumerations()
    {
        var approved = new[]
        {
            "daily-report-shift", "daily-report-product-sort", "movement-type", "recipe-target-type",
            "Lọc theo trạng thái", "promotion-kind", "receipt-adapter", "paper-width", "invoice-mode", "einvoice-provider", "einvoice-api", "label-transport",
            "Trạng thái bàn", "Lọc bàn theo trạng thái", "Lọc quầy theo trạng thái", "loyalty-basis", "edc-mode", "shift-business-date-policy", "charge-kind", "charge-vat",
            "import-module", "duplicate-policy", "coupon-admin-kind", "qr-provider",
            "reconciliation-status", "reconciliation-resolution-filter", "reconciliation-resolution",
            "Lọc trạng thái nguyên liệu", "Lọc loại phiếu", "Lọc trạng thái nhà cung cấp", "Lọc loại công thức"
        };
        var pages = Directory.EnumerateFiles(RepositoryPath("src/Pos.App/Components/Pages"), "*.razor", SearchOption.AllDirectories);
        var violations = pages.SelectMany(path => SelectOpenRegex().Matches(File.ReadAllText(path))
                .Where(match => !approved.Any(value => match.Value.Contains(value, StringComparison.Ordinal)))
                .Select(match => $"{Relative(path)} uses a non-approved Select. Dynamic entity lists must use PosCombobox: {match.Value}"))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Inventory_entity_selectors_use_searchable_comboboxes()
    {
        var source = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/InventoryManagement.razor"));
        var ids = new[] { "movement-ingredient", "purchase-supplier", "purchase-ingredient", "recipe-product", "recipe-ingredient" };
        var violations = ids.Where(id => !Regex.IsMatch(source, $@"<PosCombobox\b[^>]*\bId=""{Regex.Escape(id)}""", RegexOptions.Singleline)).ToList();

        Assert.True(violations.Count == 0, $"Inventory entity selectors must use PosCombobox: {string.Join(", ", violations)}");
    }

    [Fact]
    public void Every_page_uses_library_form_components_and_global_compact_label_type()
    {
        var pages = Directory.EnumerateFiles(RepositoryPath("src/Pos.App/Components/Pages"), "*.razor", SearchOption.AllDirectories);
        var violations = pages.SelectMany(path => NativeFormElementRegex().Matches(File.ReadAllText(path))
                .Where(match => !Regex.IsMatch(match.Value, @"^<input\b[^>]*\btype\s*=\s*""hidden""", RegexOptions.IgnoreCase))
                .Select(match => $"{Relative(path)} uses native form markup '{match.Value}'. Use the equivalent Unpoly.Blazor.Shadcn component."))
            .ToList();
        var css = File.ReadAllText(RepositoryPath("src/Pos.App/wwwroot/compact.css"));

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
        Assert.Matches(@"html\[data-density=""compact""\]\s+:is\(\s*\[data-slot=""field-label""\],\s*\[data-slot=""label""\]", css);
        Assert.Contains("font-size: 0.75rem", css);
        Assert.Contains("color: var(--foreground)", css);
        Assert.Contains(":is([data-slot=\"card-title\"], [data-slot=\"item-title\"])", css);
        Assert.Contains(":is([data-slot=\"card-description\"], [data-slot=\"item-description\"])", css);
        Assert.Contains("color: var(--card-foreground)", css);
        Assert.Contains("color: var(--muted-foreground)", css);
        var normalizedCss = Regex.Replace(css, @"\s+", " ");
        Assert.Contains("html[data-density=\"compact\"] :is( [data-slot=\"field-error\"], [data-slot=\"alert-description\"] ) { font-size: 0.75rem; line-height: 1.25; }", normalizedCss);
    }

    [Fact]
    public void Focused_route_titles_do_not_show_control_focus_rings()
    {
        var css = File.ReadAllText(RepositoryPath("src/Pos.App/wwwroot/compact.css"));

        Assert.Contains("h1[tabindex=\"-1\"]:focus", css);
        Assert.Contains("outline: none !important", css);
        Assert.Contains("box-shadow: none !important", css);
    }

    [Fact]
    public void Editor_dialogs_use_flat_compact_product_dialog_surface()
    {
        var violations = RazorFiles()
            .SelectMany(path => DialogOpenRegex().Matches(File.ReadAllText(path))
                .Where(match => match.Value.Contains("data-purpose=", StringComparison.Ordinal) && match.Value.Contains("editor-dialog", StringComparison.Ordinal))
                .Where(match => !match.Value.Contains("rounded-xl", StringComparison.Ordinal) ||
                                !match.Value.Contains("bg-card", StringComparison.Ordinal) ||
                                !match.Value.Contains("shadow-none", StringComparison.Ordinal) ||
                                !match.Value.Contains("gap-0", StringComparison.Ordinal))
                .Select(_ => $"{Relative(path)} editor dialog must use rounded-xl bg-card gap-0 shadow-none."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Legacy_cloud_dashboard_is_removed_and_cloud_settings_stay_hidden()
    {
        var settings = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/Settings.razor"));
        // Role-neutral App.xaml.cs only starts IPosAppRuntime; the Local/LanServer authority composition
        // that still wires cloud sync is MauiProgram.LocalAuthority.cs plus PosAppRuntime.cs.
        var runtime = File.ReadAllText(RepositoryPath("src/Pos.App/MauiProgram.LocalAuthority.cs"))
            + File.ReadAllText(RepositoryPath("src/Pos.App/PosAppRuntime.cs"));

        // The cloud dashboard web app is no longer part of the local-first/no-cloud product.
        var sourceRoot = RepositoryPath("src");
        Assert.False(File.Exists(Path.Combine(sourceRoot, "Pos.Cloud", "Pos.Cloud.csproj")), "src/Pos.Cloud must stay removed: Pos ships no vendor cloud dashboard.");
        Assert.False(File.Exists(Path.Combine(sourceRoot, "Pos.Commercial.Worker", "Pos.Commercial.Worker.csproj")), "The unused commercial placeholder worker must stay removed.");
        Assert.False(File.Exists(Path.Combine(RepositoryPath("tests"), "Pos.E2E.Tests", "WebViewCloudSyncTests.cs")), "The cloud dashboard E2E suite must stay removed with the dashboard app.");

        // The legacy client-side settings card stays opt-in/internal only.
        Assert.Contains("POS_ENABLE_LEGACY_CLOUD_SETTINGS", settings);
        Assert.Contains("legacy/internal", settings);
        Assert.Contains("CloudSyncCoordinator", runtime);
        Assert.DoesNotContain("cloud-password", settings, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Data_safety_warns_for_stale_backups_and_runs_after_close_shift()
    {
        var protectionPage = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/DataProtection.razor"));
        var closeShift = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/CloseShift.razor"));

        Assert.Contains("BackupHealthPolicy.Evaluate", protectionPage);
        Assert.Contains("Cần kiểm tra an toàn dữ liệu", protectionPage);
        Assert.Contains("RequiresDeviceIdentityConfirmation", protectionPage);
        Assert.Contains("Tôi xác nhận đây là máy thay thế hoặc bản sao có chủ đích", protectionPage);
        Assert.Contains("_restoreValidation?.IsValid != true", protectionPage);
        Assert.Contains("BackupDestinationDiscovery.Discover", protectionPage);
        Assert.Contains("data-backup-provider=\"onedrive\"", protectionPage);
        Assert.Contains("data-backup-provider=\"google-drive\"", protectionPage);
        Assert.Contains("POS chỉ xác nhận file đã tạo trên máy", protectionPage);
        Assert.Contains("Field Invalid=\"@CloudDestinationMissing\"", protectionPage);
        Assert.Contains("<FolderPicker Id=\"backup-directory\"", protectionPage);
        Assert.Contains("PickAsync=\"PickBackupFolderAsync\"", protectionPage);
        Assert.Contains("Sao lưu thủ công", protectionPage);
        Assert.DoesNotContain("<Input id=\"backup-directory\"", protectionPage);
        Assert.Contains("Disabled=\"@(_busy || CloudDestinationMissing)\"", protectionPage);
        Assert.Contains("CreateCloseShiftBackupIfConfiguredAsync", closeShift);
        Assert.Contains("_shiftClosed = true", closeShift);
        Assert.Contains("Ca đã kết thành công nhưng backup sau kết ca thất bại", closeShift);
    }

    [Fact]
    public void Support_diagnostics_displays_local_license_plan_support_and_limits()
    {
        var supportPage = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/SupportDiagnostics.razor"));

        Assert.Contains("Gói bản quyền", supportPage);
        Assert.Contains("Hỗ trợ / cập nhật đến", supportPage);
        Assert.Contains("Giới hạn cài đặt", supportPage);
        Assert.Contains("LicensePlans.ByCode", supportPage);
        Assert.Contains("_localStoreIdentity = await SettingsStore.GetLocalStoreIdentityAsync();", supportPage);
    }

    [Fact]
    public void Branch_reports_page_uses_shared_shell_library_controls_and_offline_service()
    {
        var page = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/BranchReports.razor"));
        var nav = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Layout/PosNavigationCatalog.cs"));

        Assert.Contains("@page \"/branch-reports\"", page);
        Assert.Contains("[RequirePermission(PosPermission.ReportsOrders)]", page);
        Assert.Contains("PosPageHeader", page);
        Assert.Contains("ui-page-shell", page);
        Assert.Contains("ui-page-scroll", page);
        Assert.Contains("ui-page-content", page);
        Assert.Contains("PosDatePicker", page);
        Assert.Contains("FileInput", page);
        Assert.Contains("IBranchReportService", page);
        Assert.Contains("PosPermission.DataImportManage", page);
        Assert.Contains("posreport", page);
        Assert.DoesNotContain("type=\"date\"", page);
        Assert.DoesNotContain("<select", page);
        Assert.Contains("/branch-reports", nav);
    }

    [Fact]
    public void Literal_icons_exist_in_the_bundled_set_and_sidebar_icons_are_unique()
    {
        var repositoryRoot = Directory.GetParent(RepositoryPath("src"))!.FullName;
        var iconCatalogPath = Path.GetFullPath(Path.Combine(repositoryRoot, "vendor", "Unpoly.Blazor.Shadcn", "src",
            "Unpoly.Blazor.Shadcn", "LucideIcons.g.cs"));
        var available = Regex.Matches(File.ReadAllText(iconCatalogPath), "\\[\"([^\"]+)\"\\]")
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        var violations = RazorFiles()
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "<Icon\\s+Name=\"([^\"@]+)\"")
                .Where(match => !available.Contains(match.Groups[1].Value))
                .Select(match => $"{Relative(path)} uses unsupported icon '{match.Groups[1].Value}', which renders an empty SVG."))
            .ToList();

        var nav = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Layout/PosNavigationCatalog.cs"));
        var navIcons = Regex.Matches(nav, "new\\(\"[^\"]+\",\\s*\"([^\"]+)\",\\s*\"/")
            .Select(match => match.Groups[1].Value)
            .ToList();
        var duplicates = navIcons.GroupBy(icon => icon, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => $"Sidebar icon '{group.Key}' is used {group.Count()} times.");

        violations.AddRange(duplicates);
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Runtime_composition_registers_production_PayOS_and_webhook_processing()
    {
        // PayOS and webhook wiring belongs to the local-authority composition that the Local and
        // LanServer roles share; the LAN Client build must never reference it (LanDeploymentRoleTests).
        var source = File.ReadAllText(RepositoryPath("src/Pos.App/MauiProgram.LocalAuthority.cs"));

        Assert.Contains("new PayOsPaymentProvider(settings, sp.GetRequiredService<HttpClient>()", source);
        Assert.Contains("AddSingleton<IPaymentWebhookProcessor, PaymentWebhookProcessor>()", source);
        Assert.Contains("AddSingleton<IPaymentReconciliationStore>", source);
    }

    private static IEnumerable<string> RazorFiles() =>
        Directory.EnumerateFiles(RepositoryPath("src/Pos.App/Components"), "*.razor", SearchOption.AllDirectories);

    // app.css and the *.v3.css twins are generated Tailwind output (both gitignored except the tracked
    // v4 app.css) and may carry literal tokens copied from the brand baseline they mirror.
    private static bool IsCompiledStylesheet(string fileName) =>
        string.Equals(fileName, "app.css", StringComparison.OrdinalIgnoreCase)
        || fileName.EndsWith(".v3.css", StringComparison.OrdinalIgnoreCase);

    private static string RepositoryPath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate) || Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"Could not locate repository path '{Path.Combine(parts)}'.");
    }

    private static string Relative(string path) => Path.GetRelativePath(RepositoryPath("."), path).Replace('\\', '/');

    [GeneratedRegex(@"\bshadow-(?!none\b)[A-Za-z0-9_/\[\].:-]+|\bshadow-e\d+\b")]
    private static partial Regex ShadowTokenRegex();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b")]
    private static partial Regex HexColorRegex();

    [GeneratedRegex(@"\bUS-?\d+\b", RegexOptions.IgnoreCase)]
    private static partial Regex StoryIdentifierRegex();

    [GeneratedRegex(@"<h1[^>]*class=""([^""]*)""", RegexOptions.Singleline)]
    private static partial Regex H1ClassRegex();

    [GeneratedRegex(@"<Dialog\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex DialogOpenRegex();

    [GeneratedRegex(@"<(?:input|Input)\b[^>]*\b[Tt]ype\s*=\s*""(?:date|datetime-local)""|<Calendar\b", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NativeDateOrCalendarRegex();

    [GeneratedRegex(@"<Select\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex SelectOpenRegex();

    [GeneratedRegex(@"<(?:label|input|select|textarea|button)\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex NativeFormElementRegex();
}
