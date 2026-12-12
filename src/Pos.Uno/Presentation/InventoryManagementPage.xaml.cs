using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class InventoryManagementPage : UserControl
{
    private readonly InventoryManagementViewModel _viewModel;
    private InventoryManagementModel _model => _viewModel.Model;
    private bool _suppressSelection;

    public InventoryManagementPage(InventoryManagementViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppressSelection = true;
        try
        {
            await _model.InitializeAsync();
        }
        finally
        {
            _suppressSelection = false;
        }
        ApplyActiveTab(0);
    }

    private async void OnSectionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text } && int.TryParse(text, out var section))
        {
            ApplyActiveTab(section);
            await _model.SelectSectionAsync(section);
        }
    }

    private void ApplyActiveTab(int section)
    {
        var active = (Style)Application.Current.Resources["PosTabActiveButtonStyle"];
        var outline = (Style)Application.Current.Resources["PosTabInactiveButtonStyle"];

        TabIngredientsBtn.Style = section == 0 ? active : outline;
        TabMovementsBtn.Style = section == 1 ? active : outline;
        TabPurchasingBtn.Style = section == 2 ? active : outline;
        TabRecipesBtn.Style = section == 3 ? active : outline;
        TabSuppliersBtn.Style = section == 4 ? active : outline;
        TabGroupsBtn.Style = section == 5 ? active : outline;
        TabMarginBtn.Style = section == 6 ? active : outline;

        SectionIngredientsPanel.Visibility = section == 0 ? Visibility.Visible : Visibility.Collapsed;
        SectionMovementsPanel.Visibility = section == 1 ? Visibility.Visible : Visibility.Collapsed;
        SectionPurchasingPanel.Visibility = section == 2 ? Visibility.Visible : Visibility.Collapsed;
        SectionRecipesPanel.Visibility = section == 3 ? Visibility.Visible : Visibility.Collapsed;
        SectionSuppliersPanel.Visibility = section == 4 ? Visibility.Visible : Visibility.Collapsed;
        SectionGroupsPanel.Visibility = section == 5 ? Visibility.Visible : Visibility.Collapsed;
        SectionMarginPanel.Visibility = section == 6 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnIngredientGroupChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (IngGroupCombo.SelectedItem is InventoryChoiceItem item)
            await _model.IngredientGroupInput.UpdateAsync(_ => item.Id);
    }

    private async void OnIngredientFilterChanged(object sender, object e)
    {
        if (_suppressSelection) return;
        var groupId = (IngFilterGroupCombo.SelectedItem as InventoryChoiceItem)?.Id ?? "all";
        var status = (IngStatusFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "active";
        await _model.ApplyIngredientFiltersAsync(IngSearchBox.Text ?? string.Empty, groupId, status);
    }

    private async void OnClearIngredientFilterClicked(object sender, RoutedEventArgs e)
    {
        _suppressSelection = true;
        try
        {
            IngSearchBox.Text = string.Empty;
            IngFilterGroupCombo.SelectedIndex = 0;
            IngStatusFilterCombo.SelectedIndex = 0;
            await _model.ClearIngredientFiltersAsync();
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private async void OnEditIngredientClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryIngredientRow row })
            await _model.EditIngredientAsync(row);
    }

    private async void OnArchiveIngredientClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryIngredientRow row })
            await _model.ArchiveIngredientAsync(row);
    }

    private async void OnRestoreIngredientClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryIngredientRow row })
            await _model.RestoreIngredientAsync(row);
    }

    private async void OnMovementTypeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (MovementTypeCombo.SelectedItem is ComboBoxItem { Tag: string type })
            await _model.MovementTypeInput.UpdateAsync(_ => type);
    }

    private async void OnMovementIngredientChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (MovementIngredientCombo.SelectedItem is InventoryChoiceItem item)
            await _model.MovementIngredientInput.UpdateAsync(_ => item.Id);
    }

    private async void OnMovementFilterChanged(object sender, object e)
    {
        if (_suppressSelection) return;
        var type = (MovTypeFilterCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
        var ingId = (MovIngFilterCombo.SelectedItem as InventoryChoiceItem)?.Id ?? string.Empty;
        await _model.ApplyMovementFiltersAsync(MovSearchBox.Text ?? string.Empty, type, ingId);
    }

    private async void OnPurchaseSupplierChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (PurchaseSupplierCombo.SelectedItem is InventoryChoiceItem item)
            await _model.PurchaseSupplierInput.UpdateAsync(_ => item.Id);
    }

    private async void OnPurchaseIngredientChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (PurchaseIngredientCombo.SelectedItem is InventoryChoiceItem item)
            await _model.PurchaseIngredientInput.UpdateAsync(_ => item.Id);
    }

    private async void OnPurchaseInputChanged(object sender, TextChangedEventArgs e)
        => await _model.UpdatePurchaseTotalAsync();

    private async void OnRecipeTargetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        var targetType = (RecipeTargetTypeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Product";
        var productId = (RecipeProductCombo.SelectedItem as InventoryChoiceItem)?.Id ?? string.Empty;
        await _model.SelectRecipeTargetAsync(targetType, productId, string.Empty);
    }

    private async void OnRecipeVariantChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (RecipeVariantCombo.SelectedItem is InventoryChoiceItem item)
        {
            var targetType = (RecipeTargetTypeCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "Product";
            var productId = (RecipeProductCombo.SelectedItem as InventoryChoiceItem)?.Id ?? string.Empty;
            await _model.SelectRecipeTargetAsync(targetType, productId, item.Id);
        }
    }

    private async void OnRecipeIngredientChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSelection) return;
        if (RecipeIngredientCombo.SelectedItem is InventoryChoiceItem item)
            await _model.RecipeIngredientInput.UpdateAsync(_ => item.Id);
    }

    private async void OnRemoveRecipeDraftClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryRecipeDraftRow draft })
            await _model.RemoveRecipeDraftAsync(draft);
    }

    private async void OnEditRecipeLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryRecipeSavedRow row })
            await _model.BeginEditRecipeLineAsync(row);
    }

    private async void OnDeleteRecipeLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryRecipeSavedRow row })
            await _model.DeleteRecipeLineAsync(row);
    }

    private async void OnEditRecipeGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryRecipeGroupRow group })
            await _model.EditRecipeGroupAsync(group);
    }

    private async void OnDeleteRecipeGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryRecipeGroupRow group })
            await _model.DeleteRecipeGroupAsync(group);
    }

    private async void OnEditSupplierClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventorySupplierRow row })
            await _model.EditSupplierAsync(row);
    }

    private async void OnArchiveSupplierClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventorySupplierRow row })
            await _model.ArchiveSupplierAsync(row);
    }

    private async void OnRestoreSupplierClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventorySupplierRow row })
            await _model.RestoreSupplierAsync(row);
    }

    private async void OnMoveGroupUpClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryGroupRow row })
            await _model.MoveGroupUpAsync(row);
    }

    private async void OnMoveGroupDownClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryGroupRow row })
            await _model.MoveGroupDownAsync(row);
    }

    private async void OnEditGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryGroupRow row })
            await _model.EditGroupAsync(row);
    }

    private async void OnArchiveGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryGroupRow row })
            await _model.ArchiveGroupAsync(row);
    }

    private async void OnRestoreGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryGroupRow row })
            await _model.RestoreGroupAsync(row);
    }

    private async void OnDeleteGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: InventoryGroupRow row })
            await _model.DeleteGroupAsync(row);
    }
}
