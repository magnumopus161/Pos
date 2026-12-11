using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class PaymentReconciliationPage : UserControl
{
    private readonly PaymentReconciliationViewModel _viewModel;
    private PaymentReconciliationModel _model => _viewModel.Model;
    private bool _suppress;

    public PaymentReconciliationPage(PaymentReconciliationViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try { await _model.InitializeAsync(); }
        finally { _suppress = false; }
    }

    private async void OnFiltersChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        var status = (StatusFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        var res = (ResolutionFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        await _model.ApplyFiltersAsync(status, res);
    }

    private async void OnClearFiltersClicked(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try
        {
            StatusFilterCombo.SelectedIndex = 0;
            ResolutionFilterCombo.SelectedIndex = 0;
            await _model.ClearFiltersAsync();
        }
        finally { _suppress = false; }
    }

    private async void OnResolveClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PaymentReconciliationRow row })
            await _model.BeginResolveAsync(row);
    }

    private async void OnResolveKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResolveKindCombo.SelectedItem is ComboBoxItem { Tag: string kind })
            await _model.ResolveKindInput.UpdateAsync(_ => kind);
    }
}
