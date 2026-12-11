using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class CustomerManagementPage : UserControl
{
    private readonly CustomerManagementViewModel _viewModel;
    private CustomerManagementModel _model => _viewModel.Model;
    private bool _suppress;

    public CustomerManagementPage(CustomerManagementViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try
        {
            await _model.InitializeAsync();
        }
        finally
        {
            _suppress = false;
        }
    }

    private async void OnNewTierChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (NewCustomerTierCombo.SelectedItem is CustomerChoiceItem item)
            await _model.NewTierInput.UpdateAsync(_ => item.Id);
    }

    private async void OnFiltersChanged(object sender, object e)
    {
        if (_suppress) return;
        var tier = (TierFilterCombo.SelectedItem as CustomerChoiceItem)?.Id ?? "all";
        var status = (StatusFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "active";
        await _model.ApplyFiltersAsync(SearchBox.Text ?? string.Empty, tier, status);
    }

    private async void OnClearFiltersClicked(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try
        {
            SearchBox.Text = string.Empty;
            TierFilterCombo.SelectedIndex = 0;
            StatusFilterCombo.SelectedIndex = 0;
            await _model.ClearFiltersAsync();
        }
        finally
        {
            _suppress = false;
        }
    }

    private async void OnSaveTierClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CustomerTierRow row })
            await _model.SaveTierAsync(row);
    }

    private async void OnSaveCustomerClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CustomerRow row })
            await _model.SaveCustomerRowAsync(row);
    }

    private async void OnArchiveCustomerClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CustomerRow row })
            await _model.ArchiveCustomerAsync(row);
    }

    private async void OnRestoreCustomerClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CustomerRow row })
            await _model.RestoreCustomerAsync(row);
    }

    private async void OnShowHistoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CustomerRow row })
            await _model.ShowHistoryAsync(row);
    }

    private async void OnHistoryOrderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (HistoryOrderCombo.SelectedItem is CustomerChoiceItem item)
            await _model.LoyaltyReverseOrderCodeInput.UpdateAsync(_ => item.Id);
    }
}
