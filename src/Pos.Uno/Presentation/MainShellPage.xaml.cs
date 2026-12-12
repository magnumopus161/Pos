using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Services;

namespace Pos.Uno.Presentation;

public sealed partial class MainShellPage : UserControl
{
    private readonly IServiceProvider _services;
    private readonly NavigationCoordinator _navigation;
    private PosRoute? _lastRenderedRoute;
    private string? _lastRenderedHref;
    private string? _lastMessage;
    private bool? _lastWasFullBleed;
    private string? _lastMenuSignature;

    public MainShellPage(IServiceProvider services)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _navigation = services.GetRequiredService<NavigationCoordinator>();
        InitializeComponent();
        _navigation.Navigated += OnNavigated;
        _navigation.DestinationsChanged += OnDestinationsChanged;
    }

    private void OnDestinationsChanged(object? sender, EventArgs e)
    {
        DispatcherQueue.TryEnqueue(async () =>
        {
            if (ShellNavView.Visibility == Visibility.Visible)
                await RefreshMenuItemsAsync(_navigation.CurrentHref);
        });
    }

    public async Task InitializeAsync()
    {
        await _navigation.ResolveAndNavigateAsync();
    }

    private void OnNavigated(object? sender, NavigationChangedEventArgs e)
    {
        DispatcherQueue.TryEnqueue(async () => await RenderRouteAsync(e));
    }

    private async Task RenderRouteAsync(NavigationChangedEventArgs e)
    {
        var session = _services.GetRequiredService<IPosSession>();
        var isFullBleed = e.Route is PosRoute.Setup or PosRoute.Login or PosRoute.OpenShift or PosRoute.Checkout or PosRoute.AccessDenied
            || (e.Route == PosRoute.ConnectServer && (!session.IsAuthenticated || !session.HasOpenShift));
        if (_lastRenderedRoute == e.Route
            && string.Equals(_lastRenderedHref, e.Href, StringComparison.OrdinalIgnoreCase)
            && string.Equals(_lastMessage, e.Message, StringComparison.Ordinal)
            && _lastWasFullBleed == isFullBleed)
        {
            return;
        }

        _lastRenderedRoute = e.Route;
        _lastMessage = e.Message;
        _lastRenderedHref = e.Href;
        _lastWasFullBleed = isFullBleed;

        if (isFullBleed)
        {
            ShellNavView.Visibility = Visibility.Collapsed;
            FullBleedHost.Visibility = Visibility.Visible;
            WorkspaceHost.Content = null;

            FullBleedHost.Content = e.Route switch
            {
                PosRoute.Setup => new SetupPage(_services.GetRequiredService<SetupViewModel>()),
                PosRoute.Login => new LoginPage(_services.GetRequiredService<LoginViewModel>()),
                PosRoute.OpenShift => new OpenShiftPage(_services.GetRequiredService<OpenShiftViewModel>()),
                PosRoute.Checkout => new CheckoutPage(_services.GetRequiredService<CheckoutViewModel>()),
                PosRoute.ConnectServer => new ConnectServerPage(_services.GetRequiredService<ConnectServerViewModel>()),
                _ => BuildMessageView(
                    e.Title ?? "Không có quyền truy cập",
                    e.Message ?? "Tài khoản hiện tại không có quyền mở màn hình này.",
                    showBackToSales: false)
            };
            return;
        }

        FullBleedHost.Visibility = Visibility.Collapsed;
        FullBleedHost.Content = null;
        ShellNavView.Visibility = Visibility.Visible;
        ShellNavView.IsBackEnabled = _navigation.CanGoBack;

        await RefreshMenuItemsAsync(e.Href);

        if (e.Route is PosRoute.OrderScreen
            or PosRoute.OpenBills
            or PosRoute.Orders
            or PosRoute.TransactionHistory
            or PosRoute.CashLedger
            or PosRoute.CloseShift
            or PosRoute.MenuManagement
            or PosRoute.DiningManagement
            or PosRoute.Kitchen
            or PosRoute.Reservations
            or PosRoute.DailyRevenueReport
            or PosRoute.UserManagement
            or PosRoute.InventoryManagement
            or PosRoute.CustomerManagement
            or PosRoute.PromotionManagement
            or PosRoute.PricingManagement
            or PosRoute.Settings
            or PosRoute.Functions
            or PosRoute.FinancialCorrections
            or PosRoute.EInvoiceOperations
            or PosRoute.PaymentReconciliation
            or PosRoute.BranchReports
            or PosRoute.OnlineOrders
            or PosRoute.Workforce
            or PosRoute.DataProtection
            or PosRoute.DataOnboarding
            or PosRoute.HardwareSupport
            or PosRoute.SupportDiagnostics
            or PosRoute.SelfOrders
            or PosRoute.WaiterDevices
            or PosRoute.ConnectServer)
        {
            ShellHeader.Visibility = Visibility.Collapsed;
            WorkspaceHost.Content = e.Route switch
            {
                PosRoute.OrderScreen => new OrderScreenPage(_services.GetRequiredService<OrderScreenViewModel>()),
                PosRoute.OpenBills => new OpenBillsPage(_services.GetRequiredService<OpenBillsViewModel>()),
                PosRoute.Orders => new OrdersPage(_services.GetRequiredService<OrdersViewModel>(), _services),
                PosRoute.TransactionHistory => new TransactionHistoryPage(
                    _services.GetRequiredService<TransactionHistoryViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>(),
                    _services),
                PosRoute.CashLedger => new CashLedgerPage(
                    _services.GetRequiredService<CashLedgerViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>(),
                    _services.GetRequiredService<IPosSession>()),
                PosRoute.CloseShift => new CloseShiftPage(
                    _services.GetRequiredService<CloseShiftViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>()),
                PosRoute.MenuManagement => new MenuManagementPage(_services.GetRequiredService<MenuManagementViewModel>()),
                PosRoute.DiningManagement => new DiningManagementPage(_services.GetRequiredService<DiningManagementViewModel>()),
                PosRoute.Kitchen => new KitchenPage(_services.GetRequiredService<KitchenViewModel>()),
                PosRoute.Reservations => new ReservationsPage(_services.GetRequiredService<ReservationsViewModel>()),
                PosRoute.DailyRevenueReport => new DailyRevenueReportPage(
                    _services.GetRequiredService<DailyRevenueReportViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>()),
                PosRoute.UserManagement => new UserManagementPage(_services.GetRequiredService<UserManagementViewModel>()),
                PosRoute.InventoryManagement => new InventoryManagementPage(_services.GetRequiredService<InventoryManagementViewModel>()),
                PosRoute.CustomerManagement => new CustomerManagementPage(_services.GetRequiredService<CustomerManagementViewModel>()),
                PosRoute.PromotionManagement => new PromotionManagementPage(_services.GetRequiredService<PromotionManagementViewModel>()),
                PosRoute.PricingManagement => new PricingManagementPage(_services.GetRequiredService<PricingManagementViewModel>()),
                PosRoute.Settings => new SettingsPage(_services.GetRequiredService<SettingsViewModel>()),
                PosRoute.Functions => new FunctionsPage(_services.GetRequiredService<FunctionsViewModel>()),
                PosRoute.FinancialCorrections => new FinancialCorrectionsPage(_services.GetRequiredService<FinancialCorrectionsViewModel>()),
                PosRoute.EInvoiceOperations => new EInvoiceOperationsPage(_services.GetRequiredService<EInvoiceOperationsViewModel>()),
                PosRoute.PaymentReconciliation => new PaymentReconciliationPage(_services.GetRequiredService<PaymentReconciliationViewModel>()),
                PosRoute.BranchReports => new BranchReportsPage(_services.GetRequiredService<BranchReportsViewModel>()),
                PosRoute.OnlineOrders => new OnlineOrdersPage(_services.GetRequiredService<OnlineOrdersViewModel>()),
                PosRoute.Workforce => new WorkforcePage(
                    _services.GetRequiredService<WorkforceViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>()),
                PosRoute.DataProtection => new DataProtectionPage(_services.GetRequiredService<DataProtectionViewModel>()),
                PosRoute.DataOnboarding => new DataOnboardingPage(
                    _services.GetRequiredService<DataOnboardingViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>()),
                PosRoute.HardwareSupport => new HardwareSupportPage(
                    _services.GetRequiredService<HardwareSupportViewModel>(),
                    _services.GetRequiredService<IPosAppEnvironment>()),
                PosRoute.SupportDiagnostics => new SupportDiagnosticsPage(_services.GetRequiredService<SupportDiagnosticsViewModel>()),
                PosRoute.SelfOrders => new SelfOrdersPage(_services.GetRequiredService<SelfOrdersViewModel>()),
                PosRoute.WaiterDevices => new WaiterDevicesPage(_services.GetRequiredService<WaiterDevicesViewModel>()),
                PosRoute.ConnectServer => new ConnectServerPage(_services.GetRequiredService<ConnectServerViewModel>()),
                _ => BuildMessageView("Chức năng", string.Empty, showBackToSales: true)
            };
        }
        else
        {
            ShellHeader.Title = e.Title ?? "Chức năng";
            ShellHeader.Visibility = Visibility.Visible;
            WorkspaceHost.Content = BuildMessageView(
                e.Title ?? "Chức năng",
                $"Màn hình {e.Href} nằm trong Phase 3 của lộ trình chuyển đổi sang Uno Platform.",
                showBackToSales: true);
        }
    }

    private async Task RefreshMenuItemsAsync(string currentHref)
    {
        var destinations = await _navigation.GetVisibleDestinationsAsync();
        var signature = string.Join("|", destinations.Select(d => $"{d.Href}\t{d.Label}\t{d.SymbolGlyph}"));
        if (!string.Equals(signature, _lastMenuSignature, StringComparison.Ordinal))
        {
            _lastMenuSignature = signature;
            ShellNavView.MenuItems.Clear();

            foreach (var dest in destinations)
            {
                ShellNavView.MenuItems.Add(new NavigationViewItem
                {
                    Content = dest.Label,
                    Tag = dest,
                    Icon = new FontIcon { Glyph = dest.SymbolGlyph }
                });
            }
        }

        NavigationViewItem? selectedItem = null;
        foreach (var item in ShellNavView.MenuItems)
        {
            if (item is NavigationViewItem { Tag: PosNavDestination dest } navItem
                && string.Equals(dest.Href, currentHref, StringComparison.OrdinalIgnoreCase))
            {
                selectedItem = navItem;
                break;
            }
        }

        if (selectedItem is not null && !ReferenceEquals(ShellNavView.SelectedItem, selectedItem))
        {
            ShellNavView.SelectedItem = selectedItem;
        }
    }

    private async void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.InvokedItemContainer?.Tag is string tag)
        {
            if (tag == "__functions__")
            {
                await _navigation.ResolveAndNavigateAsync("/functions");
                return;
            }
            if (tag == "__logout__")
            {
                _navigation.Logout();
                return;
            }
        }

        if (args.InvokedItemContainer?.Tag is PosNavDestination dest)
        {
            await _navigation.NavigateToDestinationAsync(dest);
        }
    }

    private void OnBackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
    {
        _navigation.GoBack();
    }

    private UIElement BuildMessageView(string title, string description, bool showBackToSales)
    {
        var panel = new StackPanel
        {
            Spacing = 12,
            MaxWidth = 420,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            Style = (Style)Application.Current.Resources["PosPageTitleStyle"],
            HorizontalAlignment = HorizontalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = description,
            Style = (Style)Application.Current.Resources["PosFieldDescriptionStyle"],
            TextAlignment = TextAlignment.Center
        });

        if (showBackToSales)
        {
            var backButton = new Button
            {
                Content = "Quay lại Bán hàng",
                Style = (Style)Application.Current.Resources["PosPrimaryButtonStyle"],
                HorizontalAlignment = HorizontalAlignment.Center
            };
            backButton.Click += async (_, _) => await _navigation.ResolveAndNavigateAsync("/");
            panel.Children.Add(backButton);
        }

        return new Border
        {
            Style = (Style)Application.Current.Resources["PosCardBorderStyle"],
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = panel
        };
    }
}
