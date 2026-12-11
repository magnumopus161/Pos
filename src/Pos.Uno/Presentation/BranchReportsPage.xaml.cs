using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class BranchReportsPage : UserControl
{
    private readonly BranchReportsViewModel _viewModel;
    private BranchReportsModel _model => _viewModel.Model;

    public BranchReportsPage(BranchReportsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();
}
