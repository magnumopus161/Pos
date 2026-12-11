using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Uno.Services;

namespace Pos.Uno.Presentation;

public sealed partial class FunctionsPage : UserControl
{
    private readonly FunctionsViewModel _viewModel;
    private FunctionsModel _model => _viewModel.Model;

    public FunctionsPage(FunctionsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private async void OnDestinationClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PosNavDestination dest })
            await _model.NavigateToAsync(dest);
    }
}
