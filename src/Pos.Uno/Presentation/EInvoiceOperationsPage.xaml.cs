using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class EInvoiceOperationsPage : UserControl
{
    private readonly EInvoiceOperationsViewModel _viewModel;
    private EInvoiceOperationsModel _model => _viewModel.Model;

    public EInvoiceOperationsPage(EInvoiceOperationsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private async void OnReconcileClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: EInvoiceReconciliationRow row })
            await _model.ReconcileOrderAsync(row);
    }

    private async void OnRetryCorrectionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: EInvoiceCorrectionWorkRow row })
            await _model.RetryCorrectionAsync(row);
    }

    private async void OnBeginAdjustClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: EInvoiceCorrectionWorkRow row })
            await _model.BeginCorrectionAsync(row, EInvoiceCorrectionKind.Adjustment);
    }

    private async void OnBeginReplaceClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: EInvoiceCorrectionWorkRow row })
            await _model.BeginCorrectionAsync(row, EInvoiceCorrectionKind.Replacement);
    }
}
