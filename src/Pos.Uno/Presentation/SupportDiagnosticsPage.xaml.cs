using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class SupportDiagnosticsPage : UserControl
{
    private readonly SupportDiagnosticsViewModel _viewModel;
    private SupportDiagnosticsModel _model => _viewModel.Model;

    public SupportDiagnosticsPage(SupportDiagnosticsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();
}
