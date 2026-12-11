using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class ConnectServerPage : UserControl
{
    private readonly ConnectServerViewModel _viewModel;
    private ConnectServerModel _model => _viewModel.Model;

    public ConnectServerPage(ConnectServerViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private void OnUnloaded(object sender, RoutedEventArgs e)
        => _model.Dispose();

    private async void OnSelectCandidateClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LanCandidateRow row })
            await _model.SelectCandidateAsync(row);
    }
}
