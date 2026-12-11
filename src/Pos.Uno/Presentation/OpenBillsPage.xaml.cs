using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class OpenBillsPage : UserControl
{
    private readonly OpenBillsViewModel _viewModel;
    private OpenBillsModel _model => _viewModel.Model;

    public OpenBillsPage(OpenBillsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _model.Dispose();
    }

    private async void OnSelectBillClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string billId })
            await _model.SelectBillAsync(billId);
    }

    private async void OnTransferTableSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TransferTableCombo.SelectedItem is OpenBillChoiceItem choice)
            await _model.SetTransferTableIdAsync(choice.Id);
    }

    private async void OnMergeTargetSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MergeTargetCombo.SelectedItem is OpenBillChoiceItem choice)
            await _model.SetMergeTargetIdAsync(choice.Id);
    }

    private async void OnSplitQuantityTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox { Tag: int index } box)
            await _model.UpdateSplitQuantityAsync(index, box.Text ?? "0");
    }
}
