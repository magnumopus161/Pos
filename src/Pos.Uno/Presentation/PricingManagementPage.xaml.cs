using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class PricingManagementPage : UserControl
{
    private readonly PricingManagementViewModel _viewModel;
    private PricingManagementModel _model => _viewModel.Model;
    private bool _suppress;

    public PricingManagementPage(PricingManagementViewModel viewModel)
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

    private async void OnEditBookClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PriceBookRow row })
            await _model.EditBookAsync(row);
    }

    private async void OnEditChargeClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ServiceChargeRow row })
        {
            await _model.EditChargeAsync(row);
            ChargeKindCombo.SelectedIndex = row.Rule.Kind == Pos.Core.ServiceChargeKind.Percentage ? 0 : 1;
            ChargeVatCombo.SelectedIndex = row.Rule.VatTreatment == Pos.Core.ServiceChargeVatTreatment.Taxable ? 0 : 1;
        }
    }

    private async void OnBookZoneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (BookZoneCombo.SelectedItem is PricingChoiceItem item)
            await _model.BookZoneInput.UpdateAsync(_ => item.Id);
    }

    private async void OnBookProductChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (BookProductCombo.SelectedItem is PricingChoiceItem item)
            await _model.BookProductInput.UpdateAsync(_ => item.Id);
    }

    private async void OnRemoveBookPriceClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookPriceLineRow row })
            await _model.RemoveBookPriceAsync(row);
    }

    private async void OnChargeKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (ChargeKindCombo.SelectedItem is ComboBoxItem { Tag: string kind })
            await _model.ChargeKindInput.UpdateAsync(_ => kind);
    }

    private async void OnChargeVatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (ChargeVatCombo.SelectedItem is ComboBoxItem { Tag: string vat })
            await _model.ChargeVatInput.UpdateAsync(_ => vat);
    }
}
