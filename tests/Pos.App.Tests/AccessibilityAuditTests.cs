using AngleSharp.Dom;
using Bunit;
using DomElement = AngleSharp.Dom.IElement;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Layout;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class AccessibilityAuditTests : BunitContext
{
    public AccessibilityAuditTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        JSInterop.SetupVoid("pos.closeDialog", _ => true).SetVoidResult();
    }

    public static TheoryData<string, Func<AccessibilityAuditTests, INodeList>> AppSurfaces() => new()
    {
        { "login", ctx => ctx.Render<Login>().Nodes },
        { "first-run setup", ctx => ctx.Render<Setup>().Nodes },
        { "access denied", ctx => ctx.Render<AccessDenied>().Nodes },
        { "not found", ctx => ctx.Render<NotFound>().Nodes },
        { "navigation menu", ctx => ctx.Render<NavMenu>().Nodes },
        { "open shift", ctx => ctx.Render<OpenShift>().Nodes },
        { "order screen", ctx => ctx.Render<OrderScreen>().Nodes },
        { "checkout", ctx => ctx.Render<Checkout>().Nodes },
        { "transaction history", ctx => ctx.Render<TransactionHistory>().Nodes },
        { "orders", ctx => ctx.Render<Orders>().Nodes },
        { "daily revenue report", ctx => ctx.Render<Pos.App.Components.Pages.DailyRevenueReport>().Nodes },
        { "close shift", ctx => ctx.Render<CloseShift>().Nodes },
        { "branch reports", ctx => ctx.Render<BranchReports>().Nodes },
        { "settings", ctx => ctx.Render<Settings>().Nodes },
        { "hardware support", ctx => ctx.Render<HardwareSupport>().Nodes },
        { "user management", ctx => ctx.Render<UserManagement>().Nodes },
        { "order detail dialog", ctx => ctx.Render<OrderDetailDialog>(p => p.Add(c => c.Id, "detail").Add(c => c.Order, SampleOrder())).Nodes }
    };

    [Theory]
    [MemberData(nameof(AppSurfaces))]
    public async Task App_surfaces_pass_static_accessibility_audit(string surface, Func<AccessibilityAuditTests, INodeList> render)
    {
        await RegisterAuthenticatedAppServicesAsync();

        var nodes = render(this);
        AccessibilityAudit.AssertNoViolations(nodes, surface);
    }

    [Fact]
    public void Brand_design_tokens_meet_wcag_contrast_pairs()
    {
        var tokens = CssTokenContrast.ReadTokens(FindRepositoryFile("src/Pos.App/wwwroot/brand.css"));

        CssTokenContrast.AssertPair(tokens, "foreground", "background", 4.5);
        CssTokenContrast.AssertPair(tokens, "card-foreground", "card", 4.5);
        CssTokenContrast.AssertPair(tokens, "popover-foreground", "popover", 4.5);
        CssTokenContrast.AssertPair(tokens, "primary-foreground", "primary", 4.5);
        CssTokenContrast.AssertPair(tokens, "primary", "background", 4.5);
        CssTokenContrast.AssertPair(tokens, "muted-foreground", "muted", 4.5);
        CssTokenContrast.AssertPair(tokens, "accent-foreground", "accent", 4.5);
        CssTokenContrast.AssertPair(tokens, "destructive-foreground", "destructive", 4.5);
        CssTokenContrast.AssertPair(tokens, "destructive-text", "destructive-light", 4.5);
        CssTokenContrast.AssertPair(tokens, "positive-text", "positive-light", 4.5);
        CssTokenContrast.AssertPair(tokens, "warning-text", "warning-light", 4.5);
        CssTokenContrast.AssertPair(tokens, "sidebar-foreground", "sidebar", 4.5);
        CssTokenContrast.AssertPair(tokens, "sidebar-primary-foreground", "sidebar-primary", 4.5);
        CssTokenContrast.AssertPair(tokens, "sidebar-accent-foreground", "sidebar-accent", 4.5);
    }

    [Fact]
    public async Task Interactive_dialog_states_pass_static_accessibility_audit()
    {
        await RegisterAuthenticatedAppServicesAsync();
        var menu = Render<MenuManagement>();
        menu.Find("button[data-target='menu-product-editor']").Click();
        AccessibilityAudit.AssertNoViolations(menu.Nodes, "menu product editor dialog");

        var users = Render<UserManagement>();
        users.FindAll("button").First(button => button.TextContent.Contains("Thêm tài khoản", StringComparison.OrdinalIgnoreCase)).Click();
        AccessibilityAudit.AssertNoViolations(users.Nodes, "user editor dialog");
    }

    private static string FindRepositoryFile(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relativePath);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException($"Could not find repository file '{relativePath}'.", relativePath);
    }

    private async Task RegisterAuthenticatedAppServicesAsync()
    {
        var productStore = new ProductStoreFake(new Product("coffee", "Cà phê sữa", 35_000m, "Cà phê", categoryId: "coffee-cat"));
        var categoryStore = new CategoryStoreFake(new Category("coffee-cat", "Cà phê"));
        var optionStore = new OptionGroupStoreFake();
        var assignmentStore = new ProductOptionAssignmentStoreFake();
        var comboStore = new ComboStoreFake(new ComboProduct("combo", "Combo sáng", 35_000m, 0));
        var orderStore = new OrderStoreFake(SampleOrder());
        var settingsStore = new SettingsStoreFake();
        var userStore = new AccessibilityUserStore(Administrator());
        var roleStore = new AccessibilityRoleStore();
        var workSessions = new AccessibilityWorkSessionStore();
        var hasher = new AccessibilityPasswordHasher();
        var auth = new AuthSession(userStore, workSessions, hasher);
        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
        var openResult = await auth.OpenShiftAsync(WorkShift.Morning, 0, DateOnly.FromDateTime(DateTime.Now));
        Assert.True(openResult.Success);

        Services.AddSingleton(new Cart());
        Services.AddSingleton<IProductStore>(productStore);
        Services.AddSingleton<ICategoryStore>(categoryStore);
        Services.AddSingleton<IOptionGroupStore>(optionStore);
        Services.AddSingleton<IProductOptionAssignmentStore>(assignmentStore);
        Services.AddSingleton<IComboStore>(comboStore);
        Services.AddSingleton<IOrderStore>(orderStore);
        Services.AddSingleton<ISalesOrderCodeIssuer>(new OrderStoreCodeIssuer(orderStore));
        Services.AddSingleton(new CustomerPurchaseHistoryService(orderStore));
        Services.AddSingleton<ISettingsStore>(settingsStore);
        Services.AddSingleton<ICustomerStore>(new InMemoryCustomerStore());
        Services.AddSingleton<ICustomerTierStore>(new InMemoryCustomerTierStore());
        Services.AddSingleton<IDiningTableStore>(new EmptyDiningTableStore());
        Services.AddSingleton<IKitchenTicketStore>(new EmptyKitchenTicketStore());
        Services.AddSingleton<IReceiptPrinter>(new PrinterFake());
        Services.AddSingleton<IEInvoiceProvider>(new SandboxEInvoiceProvider());
        Services.AddSingleton<IProtectedCredentialStore>(new AccessibilityCredentialStore());
        Services.AddSingleton<IPaymentConfigurationAuditStore>(new AccessibilityPaymentConfigurationAuditStore());
        Services.AddSingleton<IPaymentConfigurationService, PaymentConfigurationService>();
        Services.AddSingleton<ICashDrawer>(new AccessibilityCashDrawer());
        Services.AddSingleton<IHardwareSupportService>(new AccessibilityHardwareSupportService());
        Services.AddSingleton<IWorkSessionReportStore>(new WorkSessionReportStoreFake(new WorkSessionReport("session-a11y", "admin", "Quản trị", UserRole.Administrator, DateOnly.FromDateTime(DateTime.Now), WorkShift.Morning, 0, DateTimeOffset.Now)));
        Services.AddSingleton<ICloseShiftService>(new AccessibilityCloseShiftService(auth));
        Services.AddSingleton<IDataProtectionService>(new AccessibilityDataProtectionService());
        Services.AddSingleton<IDataOnboardingService>(new AccessibilityDataOnboardingService());
        Services.AddSingleton<IBranchReportService>(new AccessibilityBranchReportService());
        Services.AddSingleton<IDailyRevenueReportService>(new AccessibilityRevenueService());
        Services.AddSingleton(auth);
        Services.AddSingleton<ICheckoutGateway>(new LocalCheckoutGateway(orderStore, settingsStore, auth, Services));
        Services.AddSingleton<IPosSession>(sp => sp.GetRequiredService<AuthSession>());
        Services.AddScoped<Pos.App.Components.Layout.PosNavigationState>();
        Services.AddSingleton(new CatalogAdministration(categoryStore, optionStore, assignmentStore, comboStore));
        Services.AddSingleton<IUserAdministration>(new UserAdministration(userStore, roleStore, hasher, auth));
        Services.AddSingleton<IRoleAdministration>(new RoleAdministration(roleStore, auth));
    }

    private sealed class AccessibilityDataOnboardingService : IDataOnboardingService
    {
        public string Template(DataImportModule module) => DataImportCsv.Template(module);
        public Task<DataImportPreview> PreviewAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string csv, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<DataImportBatch> CommitAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string fileName, string csv, string expectedFingerprint, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<DataImportBatch>> BatchesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<DataImportBatch>>([]);
        public Task<ImportRollbackResult> RollbackAsync(string batchId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OnboardingChecklist> ChecklistAsync(CancellationToken cancellationToken = default) => Task.FromResult(new OnboardingChecklist([]));
        public Task<OnboardingChecklist> ConfirmGoLiveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task BeginFirstRunAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> FirstRunPendingAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<OnboardingProgress> ProgressAsync(CancellationToken cancellationToken = default) => Task.FromResult(new OnboardingProgress("seller-vat", DateTimeOffset.Now));
        public Task<OnboardingProgress> SetCurrentStepAsync(string stepCode, CancellationToken cancellationToken = default) => Task.FromResult(new OnboardingProgress(stepCode, DateTimeOffset.Now));
    }

    private static UserAccount Administrator()
    {
        var now = DateTimeOffset.Now;
        return new UserAccount("admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            new AccessibilityPasswordHasher().Hash("admin-password"), AccessPolicy.Defaults(UserRole.Administrator), true, now, now);
    }

    private static Order SampleOrder() => new(
        "ORD-A11Y", DateTimeOffset.Now,
        [new OrderItem("Cà phê sữa", 35_000m, 1)],
        35_000m, 0.08m, 2_800m, 37_800m, PaymentMethod.Cash,
        50_000m, 12_200m, OrderStatus.Paid, "Khách thử", "Mang đi", CashierName: "Thu ngân A");

    private static class AccessibilityAudit
    {
        public static void AssertNoViolations(INodeList nodes, string surface)
        {
            var root = nodes.OfType<DomElement>().FirstOrDefault();
            Assert.NotNull(root);
            var violations = new List<string>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var duplicateIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var element in root.QuerySelectorAll("[id]"))
            {
                var id = element.Id;
                if (!string.IsNullOrWhiteSpace(id) && !ids.Add(id)) duplicateIds.Add(id);
            }
            violations.AddRange(duplicateIds.Select(id => $"Duplicate id '#{id}'."));

            foreach (var image in root.QuerySelectorAll("img").Where(element => !IsHidden(element)))
                if (!image.HasAttribute("alt")) violations.Add(Describe(image, "Image must include alt text."));

            foreach (var control in root.QuerySelectorAll("input:not([type='hidden']), select, textarea").Where(element => !IsHidden(element)))
                if (!HasAccessibleName(control, root)) violations.Add(Describe(control, "Form control must have a label, aria-label, aria-labelledby, title, placeholder, or wrapping label."));

            foreach (var button in root.QuerySelectorAll("button, [role='button'], a[href]").Where(element => !IsHidden(element)))
                if (!HasAccessibleName(button, root)) violations.Add(Describe(button, "Interactive control must have an accessible name."));

            foreach (var radio in root.QuerySelectorAll("[role='radio']").Where(element => !IsHidden(element)))
                if (!radio.HasAttribute("aria-checked")) violations.Add(Describe(radio, "Custom radio must expose aria-checked."));

            foreach (var dialog in root.QuerySelectorAll("[role='dialog'], dialog").Where(element => !IsHidden(element)))
                if (!HasAccessibleName(dialog, root)) violations.Add(Describe(dialog, "Dialog must have an accessible name."));

            foreach (var labelled in root.QuerySelectorAll("[aria-labelledby]"))
            {
                var missing = labelled.GetAttribute("aria-labelledby")!
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Where(id => root.QuerySelector($"#{CssEscape(id)}") is null)
                    .ToList();
                if (missing.Count > 0) violations.Add(Describe(labelled, $"aria-labelledby references missing id(s): {string.Join(", ", missing)}."));
            }

            Assert.True(violations.Count == 0, $"Accessibility violations in {surface}:{Environment.NewLine}- {string.Join(Environment.NewLine + "- ", violations)}");
        }

        private static bool HasAccessibleName(DomElement element, DomElement root) =>
            !string.IsNullOrWhiteSpace(element.GetAttribute("aria-label")) ||
            !string.IsNullOrWhiteSpace(element.GetAttribute("title")) ||
            !string.IsNullOrWhiteSpace(element.TextContent) ||
            !string.IsNullOrWhiteSpace(element.GetAttribute("placeholder")) ||
            element.Closest("label") is not null ||
            LabelFor(element, root) is not null ||
            LabelledBy(element, root);

        private static DomElement? LabelFor(DomElement element, DomElement root) =>
            string.IsNullOrWhiteSpace(element.Id) ? null : root.QuerySelector($"label[for='{CssEscape(element.Id)}']");

        private static bool LabelledBy(DomElement element, DomElement root) =>
            (element.GetAttribute("aria-labelledby") ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(id => !string.IsNullOrWhiteSpace(root.QuerySelector($"#{CssEscape(id)}")?.TextContent));

        private static bool IsHidden(DomElement element) =>
            element.HasAttribute("hidden") ||
            string.Equals(element.GetAttribute("aria-hidden"), "true", StringComparison.OrdinalIgnoreCase) ||
            element.Closest("[hidden], [aria-hidden='true']") is not null;

        private static string Describe(DomElement element, string message)
        {
            var id = string.IsNullOrWhiteSpace(element.Id) ? string.Empty : $"#{element.Id}";
            var label = element.GetAttribute("aria-label") ?? element.TextContent.Trim();
            if (label.Length > 40) label = label[..40] + "…";
            var details = string.Join(" ", element.Attributes.Select(attribute => $"{attribute.Name}=\"{attribute.Value}\"").Take(8));
            return $"<{element.LocalName}{id}{(details.Length == 0 ? string.Empty : " " + details)}> {message} {(label.Length == 0 ? string.Empty : $"Text='{label}'")}".Trim();
        }

        private static string CssEscape(string value) => value.Replace("\\", "\\\\").Replace("'", "\\'").Replace("#", "\\#");
    }

    private static class CssTokenContrast
    {
        public static IReadOnlyDictionary<string, string> ReadTokens(string path)
        {
            var rawTokens = File.ReadAllLines(path)
                .Select(line => line.Trim())
                .Where(line => line.StartsWith("--", StringComparison.Ordinal))
                .Select(line => line.TrimEnd(';'))
                .Select(line => line.Split(':', 2, StringSplitOptions.TrimEntries))
                .Where(parts => parts.Length == 2)
                .ToDictionary(parts => parts[0].TrimStart('-'), parts => parts[1], StringComparer.Ordinal);

            return rawTokens;
        }

        public static void AssertPair(IReadOnlyDictionary<string, string> tokens, string foregroundToken, string backgroundToken, double minimumRatio)
        {
            var foreground = Resolve(foregroundToken, tokens, []);
            var background = Resolve(backgroundToken, tokens, []);
            var ratio = ContrastRatio(foreground, background);
            Assert.True(ratio >= minimumRatio, $"Token pair --{foregroundToken} ({foreground}) on --{backgroundToken} ({background}) has contrast {ratio:F2}:1, expected at least {minimumRatio:F1}:1.");
        }

        private static string Resolve(string token, IReadOnlyDictionary<string, string> rawTokens, HashSet<string> seen)
        {
            Assert.True(seen.Add(token), $"Circular CSS token reference at --{token}.");
            Assert.True(rawTokens.TryGetValue(token, out var value), $"Missing CSS token --{token}.");

            if (value.StartsWith("#", StringComparison.Ordinal)) return value.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            const string prefix = "var(--";
            if (value.StartsWith(prefix, StringComparison.Ordinal) && value.EndsWith(')'))
                return Resolve(value[prefix.Length..^1], rawTokens, seen);

            throw new InvalidOperationException($"Token --{token} must resolve to a hex color for contrast validation, but was '{value}'.");
        }

        private static double ContrastRatio(string foreground, string background)
        {
            var foregroundLum = RelativeLuminance(foreground);
            var backgroundLum = RelativeLuminance(background);
            return (Math.Max(foregroundLum, backgroundLum) + 0.05) / (Math.Min(foregroundLum, backgroundLum) + 0.05);
        }

        private static double RelativeLuminance(string hex)
        {
            hex = hex.TrimStart('#');
            Assert.True(hex.Length == 6, $"Expected #RRGGBB color, got '#{hex}'.");
            static double Channel(string value)
            {
                var c = Convert.ToInt32(value, 16) / 255.0;
                return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            return 0.2126 * Channel(hex[..2]) + 0.7152 * Channel(hex[2..4]) + 0.0722 * Channel(hex[4..6]);
        }
    }

    private sealed class EmptyDiningTableStore : IDiningTableStore
    {
        public Task<IReadOnlyList<DiningArea>> AreasAsync(bool includeArchived = false) => Task.FromResult<IReadOnlyList<DiningArea>>([]);
        public Task<IReadOnlyList<DiningTable>> TablesAsync(bool includeArchived = false) => Task.FromResult<IReadOnlyList<DiningTable>>([]);
        public Task SaveAreaAsync(DiningArea area) => Task.CompletedTask;
        public Task ArchiveAreaAsync(string areaId) => Task.CompletedTask;
        public Task RestoreAreaAsync(string areaId) => Task.CompletedTask;
        public Task DeleteAreaAsync(string areaId) => Task.CompletedTask;
        public Task SaveTableAsync(DiningTable table) => Task.CompletedTask;
        public Task ArchiveTableAsync(string tableId) => Task.CompletedTask;
        public Task RestoreTableAsync(string tableId) => Task.CompletedTask;
        public Task DeleteTableAsync(string tableId) => Task.CompletedTask;
        public Task SetTableStatusAsync(string tableId, DiningTableStatus status, string? currentOrderCode = null, DateTimeOffset? expectedRevision = null) => Task.CompletedTask;
        public Task TransferTableAsync(string sourceTableId, string targetTableId, string? currentOrderCode, string actorId, string? workSessionId = null) => Task.CompletedTask;
 public Task SwitchUncommittedCartTableAsync(string sourceTableId, DateTimeOffset sourceRevision, string targetTableId, DateTimeOffset targetRevision) => Task.CompletedTask;
        public Task<IReadOnlyList<DiningTableAuditEvent>> AuditEventsAsync(int limit = 100) => Task.FromResult<IReadOnlyList<DiningTableAuditEvent>>([]);
    }

    private sealed class EmptyKitchenTicketStore : IKitchenTicketStore
    {
        public Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false) => Task.FromResult<IReadOnlyList<KitchenStation>>([]);
        public Task SaveStationAsync(KitchenStation station) => Task.CompletedTask;
        public Task ArchiveStationAsync(string stationId) => Task.CompletedTask;
        public Task SaveTicketAsync(KitchenTicket ticket) => Task.CompletedTask;
        public Task SaveTicketsAsync(IReadOnlyList<KitchenTicket> tickets) => Task.CompletedTask;
        public Task SetLineProgressAsync(string ticketId, string lineId, PreparationLineStatus status, string actorId, string? workSessionId = null) => Task.CompletedTask;
        public Task<IReadOnlyList<KitchenLineProgress>> ProgressAsync(string ticketId) => Task.FromResult<IReadOnlyList<KitchenLineProgress>>([]);
        public Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode) => Task.FromResult<IReadOnlyList<KitchenTicket>>([]);
        public Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100) => Task.FromResult<IReadOnlyList<KitchenTicket>>([]);
    }

    private sealed class AccessibilityPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class AccessibilityUserStore(params UserAccount[] users) : IUserStore
    {
        private readonly List<UserAccount> _users = [.. users];
        public Task<int> CountAsync() => Task.FromResult(_users.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>([.. _users]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult(_users.FirstOrDefault(user => user.NormalizedUsername == normalizedUsername));
        public Task<bool> TryCreateFirstAsync(UserAccount user) { if (_users.Count > 0) return Task.FromResult(false); _users.Add(user); return Task.FromResult(true); }
        public Task SaveAsync(UserAccount user) { _users.RemoveAll(existing => existing.Id == user.Id); _users.Add(user); return Task.CompletedTask; }
    }

    private sealed class AccessibilityRoleStore : IRoleStore
    {
        private readonly List<RoleRecord> _roles = [new RoleRecord(AccessPolicy.AdministratorRoleId, "Quản trị viên", AccessPolicy.NormalizeRoleName("Quản trị viên"), "Toàn quyền", true, PermissionClaimCatalog.EveryPermission, DateTimeOffset.Now, DateTimeOffset.Now)];
        public Task<IReadOnlyList<RoleRecord>> AllAsync() => Task.FromResult<IReadOnlyList<RoleRecord>>([.. _roles]);
        public Task<RoleRecord?> FindByIdAsync(string id) => Task.FromResult(_roles.FirstOrDefault(role => role.Id == id));
        public Task<AdministrationResult> SaveManagedAsync(RoleRecord role, string actorId, IReadOnlySet<PosPermission> actorClaims, bool confirmAccessReduction)
        { _roles.RemoveAll(existing => existing.Id == role.Id); _roles.Add(role); return Task.FromResult(AdministrationResult.Ok()); }
        public Task<AdministrationResult> DeleteManagedAsync(string roleId, string actorId, IReadOnlySet<PosPermission> actorClaims) => Task.FromResult(AdministrationResult.Ok());
        public Task<int> AssignedAccountCountAsync(string roleId) => Task.FromResult(0);
    }

    private sealed class AccessibilityWorkSessionStore : IWorkSessionStore
    {
        public WorkSession? Current { get; private set; }
        public Task SaveAsync(WorkSession session) { Current = session; return Task.CompletedTask; }
        public Task<WorkSession?> FindAsync(string id) => Task.FromResult(Current?.Id == id ? Current : null);
    }

    private sealed class AccessibilityCredentialStore : IProtectedCredentialStore
    {
        public bool IsConfigured(string reference) => false;
        public Task SaveAsync(string reference, string value, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DeleteAsync(string reference, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class AccessibilityPaymentConfigurationAuditStore : IPaymentConfigurationAuditStore
    {
        public Task AppendAsync(PaymentConfigurationAudit entry, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyList<PaymentConfigurationAudit>> LatestAsync(int limit = 20, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PaymentConfigurationAudit>>([]);
    }

    private sealed class AccessibilityCashDrawer : ICashDrawer
    {
        public Task<CashDrawerResult> OpenAsync(string orderCode, string actorId, string workSessionId, CashDrawerReason reason, CancellationToken cancellationToken = default) =>
            Task.FromResult(new CashDrawerResult(true));
    }

    private sealed class AccessibilityHardwareSupportService : IHardwareSupportService
    {
        public Task<HardwareProbeResult> TestReceiptPrinterAsync(CancellationToken cancellationToken = default) => Result(HardwareProbeKind.ReceiptPrinter);
        public Task<HardwareProbeResult> TestLabelPrinterAsync(CancellationToken cancellationToken = default) => Result(HardwareProbeKind.LabelPrinter);
        public Task<HardwareProbeResult> TestCashDrawerAsync(CancellationToken cancellationToken = default) => Result(HardwareProbeKind.CashDrawer);
        public Task<HardwareProbeResult> TestNetworkEndpointAsync(NetworkEndpoint endpoint, CancellationToken cancellationToken = default) => Result(HardwareProbeKind.NetworkEndpoint);
        public Task<IReadOnlyList<HardwareProbeResult>> RecentResultsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<HardwareProbeResult>>([]);
        public Task<DiagnosticBundle> ExportDiagnosticsAsync(CancellationToken cancellationToken = default) => Task.FromResult(new DiagnosticBundle("test.zip", []));
        private static Task<HardwareProbeResult> Result(HardwareProbeKind kind) => Task.FromResult(new HardwareProbeResult(kind, HardwareProbeStatus.Succeeded, "OK", "a11y", DateTimeOffset.Now, 1));
    }

    private sealed class AccessibilityCloseShiftService(AuthSession auth) : ICloseShiftService
    {
        public Task<CloseShiftDraft> DraftCurrentAsync(CancellationToken cancellationToken = default)
        {
            var session = auth.WorkSession!;
            return Task.FromResult(new CloseShiftDraft(session, session.OpeningCash, 0, 0, 0, 0m, 0m, new ShiftPaymentTotals(0, 0, 0, 0), [], DateTimeOffset.Now));
        }
        public Task<CloseShiftResult> CloseCurrentAsync(long actualCash, string note, DateTimeOffset draftCalculatedAt, CancellationToken cancellationToken = default) =>
            Task.FromResult(CloseShiftResult.Fail("Không đóng ca trong kiểm thử accessibility."));
        public Task<IReadOnlyList<CloseShiftReport>> ReportsByDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<CloseShiftReport>>([]);
    }

    private sealed class AccessibilityRevenueService : IDailyRevenueReportService
    {
        public Task<Pos.Core.DailyRevenueReport> GenerateAsync(DailyRevenueFilter filter) =>
            Task.FromResult(Pos.Core.DailyRevenueReport.Empty(filter, DateTimeOffset.Now));
    }

    private sealed class AccessibilityBranchReportService : IBranchReportService
    {
        public Task<string> ExportAsync(DateOnly from, DateOnly through, string? destinationDirectory = null, CancellationToken cancellationToken = default) =>
            Task.FromResult("a11y-branch-export.posreport");
        public Task<BranchReportAggregate> ImportAsync(IReadOnlyList<string> filePaths, CancellationToken cancellationToken = default) =>
            Task.FromResult(BranchReportAggregate.Empty(DateOnly.FromDateTime(DateTime.Today), DateOnly.FromDateTime(DateTime.Today)));
    }

    private sealed class AccessibilityDataProtectionService : IDataProtectionService
    {
        public Task<BackupStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new BackupStatus(new BackupSchedule()));
        public Task SetScheduleAsync(BackupSchedule schedule, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<string> CreateBackupAsync(string? destinationDirectory = null, bool automatic = false, CancellationToken cancellationToken = default) =>
            Task.FromResult("a11y-backup.bbbackup");
        public Task<string?> CreateCloseShiftBackupIfConfiguredAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<string?>(null);
        public Task<BackupValidation> ValidateAsync(Stream package, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BackupValidation(false, Error: "Không kiểm tra file trong kiểm thử accessibility."));
        public Task<string> QueueRestoreAsync(Stream package, string confirmation, CancellationToken cancellationToken = default) =>
            Task.FromResult("a11y-safety.bbbackup");
        public Task<string> ExportBusinessDataAsync(string? destinationDirectory = null, CancellationToken cancellationToken = default) =>
            Task.FromResult("a11y-export.zip");
        public Task RunScheduledBackupIfDueAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
