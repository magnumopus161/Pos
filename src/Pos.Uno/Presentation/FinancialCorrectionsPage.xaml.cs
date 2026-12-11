using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class FinancialCorrectionsPage : UserControl
{
    private readonly FinancialCorrectionsViewModel _viewModel;
    private FinancialCorrectionsModel _model => _viewModel.Model;

    public FinancialCorrectionsPage(FinancialCorrectionsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private async void OnCorrectionTypeClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string type })
            await _model.SetCorrectionTypeAsync(type);
    }

    private async void OnRefundMethodClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string method })
            await _model.SetRefundMethodAsync(method);
    }

    private async void OnPartialQtyChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox { Tag: int index } box)
            await _model.SetLineQuantityAsync(index, box.Text ?? "0");
    }

    private async void OnManagerPasswordChanged(object sender, RoutedEventArgs e)
        => await _model.ManagerPasswordInput.UpdateAsync(_ => ManagerPasswordBox.Password);
}
