using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class OrdersPage : UserControl
{
    private readonly OrdersViewModel _viewModel;
    private readonly IServiceProvider _services;
    private OrdersModel _model => _viewModel.Model;

    public OrdersPage(OrdersViewModel viewModel, IServiceProvider services)
    {
        _viewModel = viewModel;
        _services = services;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
    }

    private async void OnFilterClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string idxText } && int.TryParse(idxText, out var filterIndex))
            await _model.SetFilterAsync(filterIndex);
    }

    private async void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        await _model.SetSearchQueryAsync(SearchBox.Text ?? string.Empty);
    }

    private async void OnOpenDetailClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Order order })
            await OrderDetailDialog.ShowAsync(XamlRoot, order, _services);
    }
}
