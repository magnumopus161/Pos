using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class OpenShiftPage : UserControl
{
    private readonly OpenShiftViewModel _viewModel;

    public OpenShiftPage(OpenShiftViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _viewModel.Model.InitializeAsync();
    }

    private async void OnShiftClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string templateId })
        {
            await _viewModel.Model.SelectShiftAsync(templateId);
        }
    }

    private async void OnCashPresetClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string raw } && long.TryParse(raw, out var delta))
        {
            await _viewModel.Model.AddPresetCashAsync(delta);
        }
    }

    private async void OnResetCashClicked(object sender, RoutedEventArgs e)
    {
        await _viewModel.Model.ResetCashAsync();
    }
}
