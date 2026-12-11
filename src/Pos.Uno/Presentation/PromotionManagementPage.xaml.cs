using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class PromotionManagementPage : UserControl
{
    private readonly PromotionManagementViewModel _viewModel;
    private PromotionManagementModel _model => _viewModel.Model;
    private bool _suppress;

    public PromotionManagementPage(PromotionManagementViewModel viewModel)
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

    private async void OnTogglePromotionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PromotionRuleRow row })
            await _model.TogglePromotionAsync(row);
    }

    private async void OnEditPromotionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PromotionRuleRow row })
        {
            await _model.EditPromotionAsync(row);
            PromoKindCombo.SelectedIndex = row.Rule.Kind == Pos.Core.PriceAdjustmentKind.Percentage ? 0 : 1;
        }
    }

    private async void OnToggleCouponClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CouponRow row })
            await _model.ToggleCouponAsync(row);
    }

    private async void OnEditCouponClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CouponRow row })
        {
            await _model.EditCouponAsync(row);
            CouponKindCombo.SelectedIndex = row.Coupon.Kind == Pos.Core.PriceAdjustmentKind.Percentage ? 0 : 1;
        }
    }

    private async void OnPromoKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (PromoKindCombo.SelectedItem is ComboBoxItem { Tag: string kind })
            await _model.PromoKindInput.UpdateAsync(_ => kind);
    }

    private async void OnPromoGroupChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (PromoStackGroupCombo.SelectedItem is PromotionChoiceItem item)
            await _model.UpdateStackingGroupSelectionAsync(item.Id);
    }

    private async void OnCouponKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (CouponKindCombo.SelectedItem is ComboBoxItem { Tag: string kind })
            await _model.CouponKindInput.UpdateAsync(_ => kind);
    }
}
