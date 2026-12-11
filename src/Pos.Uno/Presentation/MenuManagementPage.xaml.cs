using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class MenuManagementPage : UserControl
{
    private readonly MenuManagementViewModel _viewModel;
    private MenuManagementModel _model => _viewModel.Model;

    public MenuManagementPage(MenuManagementViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
    }

    private async void OnSectionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text } && int.TryParse(text, out var section))
            await _model.SetSectionAsync(section);
    }

    private async void OnProductSearchChanged(object sender, TextChangedEventArgs e)
        => await _model.SetSearchQueryAsync(ProductSearchBox.Text ?? string.Empty);

    private async void OnCategoryFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProductCategoryFilterCombo.SelectedItem is MenuChoiceItem item)
            await _model.SetCategoryFilterAsync(item.Id);
    }

    private async void OnStatusFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProductStatusFilterCombo.SelectedItem is ComboBoxItem { Tag: string status })
            await _model.SetStatusFilterAsync(status);
    }

    private async void OnAddProductClicked(object sender, RoutedEventArgs e)
        => await ShowProductDialogAsync(null);

    private async void OnEditProductClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MenuProductRow row })
            await ShowProductDialogAsync(row);
    }

    private async Task ShowProductDialogAsync(MenuProductRow? editing)
    {
        var categories = _model.GetActiveCategories();
        var optionGroups = _model.GetAvailableOptionGroups();
        var existingAssignments = editing is null ? [] : _model.GetAssignmentsForProduct(editing.Id);

        var nameBox = CreateInput(editing?.Name ?? string.Empty, "Ví dụ: Bạc xỉu đá");
        var priceBox = CreateInput(editing?.Price.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty, "35000");
        var categoryCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = categories,
            DisplayMemberPath = "Name",
            SelectedItem = editing is null
                ? categories.FirstOrDefault()
                : categories.FirstOrDefault(c => c.Id == editing.CategoryId) ?? categories.FirstOrDefault()
        };
        var availableBox = new CheckBox
        {
            Content = "Đang bán trên POS",
            IsChecked = editing?.IsAvailable ?? true
        };

        var assignChecks = new List<(string GroupId, CheckBox EnabledBox, CheckBox RequiredBox)>();
        var assignPanel = new StackPanel { Spacing = 6 };
        foreach (var g in optionGroups)
        {
            var matched = existingAssignments.FirstOrDefault(a => a.OptionGroupId == g.Id);
            var enabledCheck = new CheckBox { Content = g.Label, IsChecked = matched is not null };
            var reqCheck = new CheckBox { Content = "Bắt buộc", IsChecked = matched?.IsRequired ?? false };
            var rowGrid = new Grid { ColumnSpacing = 8 };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.Children.Add(enabledCheck);
            Grid.SetColumn(reqCheck, 1);
            rowGrid.Children.Add(reqCheck);
            assignPanel.Children.Add(rowGrid);
            assignChecks.Add((g.Id, enabledCheck, reqCheck));
        }

        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 10, MinWidth = 420 };
        content.Children.Add(new PosField { Label = "Tên món *", FieldContent = nameBox });
        content.Children.Add(new PosField { Label = "Giá bán (VND) *", FieldContent = priceBox });
        content.Children.Add(new PosField { Label = "Danh mục *", FieldContent = categoryCombo });
        content.Children.Add(availableBox);
        if (optionGroups.Count > 0)
            content.Children.Add(new PosField { Label = "Nhóm tùy chọn áp dụng", FieldContent = assignPanel });
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? "Thêm món mới" : $"Sửa món · {editing.Name}",
            Content = new ScrollViewer { MaxHeight = 520, Content = content },
            PrimaryButtonText = "Lưu món",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var catId = (categoryCombo.SelectedItem as Category)?.Id ?? string.Empty;
                var assignments = assignChecks
                    .Where(x => x.EnabledBox.IsChecked == true)
                    .Select((x, idx) => new ProductOptionAssignment(editing?.Id ?? string.Empty, x.GroupId, idx, x.RequiredBox.IsChecked == true))
                    .ToList();
                var res = await _model.SaveProductAsync(
                    editing?.Id ?? string.Empty,
                    nameBox.Text ?? string.Empty,
                    priceBox.Text ?? string.Empty,
                    catId,
                    availableBox.IsChecked == true,
                    assignments);
                if (!res.Success)
                {
                    errorAlert.Message = res.Error ?? "Không lưu được món.";
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnToggleProductAvailableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MenuProductRow row })
            await _model.SetProductAvailableAsync(row.Id, !row.IsAvailable);
    }

    private async void OnArchiveProductClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.ArchiveProductAsync(id);
    }

    private async void OnRestoreProductClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.RestoreProductAsync(id);
    }

    private async void OnDeleteProductClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: MenuProductRow row }) return;
        if (await ConfirmDeleteAsync("Xóa món?", $"Món \"{row.Name}\" sẽ bị xóa vĩnh viễn."))
            await _model.DeleteProductAsync(row.Id);
    }

    private async void OnAddCategoryClicked(object sender, RoutedEventArgs e)
        => await ShowCategoryDialogAsync(null);

    private async void OnEditCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MenuCategoryRow row })
            await ShowCategoryDialogAsync(row);
    }

    private async Task ShowCategoryDialogAsync(MenuCategoryRow? editing)
    {
        var nameBox = CreateInput(editing?.Name ?? string.Empty, "Ví dụ: Cà phê máy");
        var activeBox = new CheckBox { Content = "Đang sử dụng", IsChecked = editing?.IsActive ?? true };
        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };

        var content = new StackPanel { Spacing = 10, MinWidth = 360 };
        content.Children.Add(new PosField { Label = "Tên danh mục *", FieldContent = nameBox });
        content.Children.Add(activeBox);
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? "Thêm danh mục" : $"Sửa danh mục · {editing.Name}",
            Content = content,
            PrimaryButtonText = "Lưu danh mục",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var res = await _model.SaveCategoryAsync(editing?.Id ?? string.Empty, nameBox.Text ?? string.Empty, activeBox.IsChecked == true);
                if (!res.Success)
                {
                    errorAlert.Message = res.Error ?? "Không lưu được danh mục.";
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnArchiveCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.ArchiveCategoryAsync(id);
    }

    private async void OnRestoreCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.RestoreCategoryAsync(id);
    }

    private async void OnDeleteCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: MenuCategoryRow row }) return;
        if (await ConfirmDeleteAsync("Xóa danh mục?", $"Danh mục \"{row.Name}\" sẽ bị xóa vĩnh viễn."))
            await _model.DeleteCategoryAsync(row.Id);
    }

    private async void OnAddOptionGroupClicked(object sender, RoutedEventArgs e)
        => await ShowOptionGroupDialogAsync(null);

    private async void OnEditOptionGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MenuOptionGroupRow row })
            await ShowOptionGroupDialogAsync(row.Group);
    }

    private async Task ShowOptionGroupDialogAsync(MenuOptionGroup? editing)
    {
        var labelBox = CreateInput(editing?.Label ?? string.Empty, "Ví dụ: Size, Độ ngọt, Topping");
        var modeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        modeCombo.Items.Add(new ComboBoxItem { Content = "Chọn một (Single)", Tag = OptionSelectionMode.Single });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Chọn nhiều (Multiple)", Tag = OptionSelectionMode.Multiple });
        modeCombo.SelectedIndex = editing?.Mode == OptionSelectionMode.Multiple ? 1 : 0;

        var minBox = CreateInput((editing?.MinSelections ?? 1).ToString(CultureInfo.InvariantCulture), "1");
        var maxBox = CreateInput((editing?.MaxSelections ?? 1).ToString(CultureInfo.InvariantCulture), "1");
        var orderBox = CreateInput((editing?.SortOrder ?? 0).ToString(CultureInfo.InvariantCulture), "0");
        var availableBox = new CheckBox { Content = "Đang dùng", IsChecked = editing?.IsAvailable ?? true };

        var valueEntries = new List<(string Id, TextBox Name, TextBox Price, CheckBox Default)>();
        var valuesPanel = new StackPanel { Spacing = 8 };

        void AddValueRow(string id, string label, decimal priceAdj, bool isDefault)
        {
            var vName = CreateInput(label, "Tên giá trị (vd: Size L)");
            var vPrice = CreateInput(priceAdj.ToString("0.##", CultureInfo.InvariantCulture), "0");
            var vDefault = new CheckBox { Content = "Mặc định", IsChecked = isDefault };
            var g = new Grid { ColumnSpacing = 6 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.Children.Add(vName);
            Grid.SetColumn(vPrice, 1);
            Grid.SetColumn(vDefault, 2);
            g.Children.Add(vPrice);
            g.Children.Add(vDefault);
            valuesPanel.Children.Add(g);
            valueEntries.Add((id, vName, vPrice, vDefault));
        }

        if (editing is not null)
        {
            foreach (var v in editing.Values.Where(x => !x.IsArchived).OrderBy(x => x.SortOrder))
                AddValueRow(v.Id, v.Label, v.PriceAdjustment, v.IsDefault);
        }
        else
        {
            AddValueRow(Guid.NewGuid().ToString("N"), string.Empty, 0m, true);
        }

        var addValBtn = new Button { Content = "+ Thêm giá trị", Style = (Style)Application.Current.Resources["PosOutlineButtonStyle"] };
        addValBtn.Click += (_, _) => AddValueRow(Guid.NewGuid().ToString("N"), string.Empty, 0m, false);

        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 10, MinWidth = 460 };
        content.Children.Add(new PosField { Label = "Tên nhóm tùy chọn *", FieldContent = labelBox });
        content.Children.Add(new PosField { Label = "Kiểu chọn", FieldContent = modeCombo });
        content.Children.Add(new PosField { Label = "Tối thiểu (khi chọn nhiều)", FieldContent = minBox });
        content.Children.Add(new PosField { Label = "Tối đa (khi chọn nhiều)", FieldContent = maxBox });
        content.Children.Add(new PosField { Label = "Thứ tự", FieldContent = orderBox });
        content.Children.Add(availableBox);
        content.Children.Add(new PosField { Label = "Các giá trị lựa chọn", FieldContent = valuesPanel });
        content.Children.Add(addValBtn);
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? "Thêm nhóm tùy chọn" : $"Sửa nhóm · {editing.Label}",
            Content = new ScrollViewer { MaxHeight = 520, Content = content },
            PrimaryButtonText = "Lưu nhóm",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var mode = (modeCombo.SelectedItem as ComboBoxItem)?.Tag is OptionSelectionMode m ? m : OptionSelectionMode.Single;
                var min = int.TryParse(minBox.Text, out var parsedMin) ? parsedMin : 1;
                var max = int.TryParse(maxBox.Text, out var parsedMax) ? parsedMax : 1;
                var sort = int.TryParse(orderBox.Text, out var parsedSort) ? parsedSort : 0;

                var vals = new List<MenuOptionValue>();
                for (var i = 0; i < valueEntries.Count; i++)
                {
                    var entry = valueEntries[i];
                    if (string.IsNullOrWhiteSpace(entry.Name.Text)) continue;
                    if (!decimal.TryParse(entry.Price.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var adj))
                    {
                        errorAlert.Message = "Mức điều chỉnh giá không hợp lệ.";
                        args.Cancel = true;
                        return;
                    }
                    vals.Add(new MenuOptionValue(entry.Id, entry.Name.Text.Trim(), adj, vals.Count, true, false, entry.Default.IsChecked == true));
                }

                var group = new MenuOptionGroup(
                    editing?.Id ?? string.Empty,
                    labelBox.Text ?? string.Empty,
                    mode,
                    min,
                    max,
                    sort,
                    availableBox.IsChecked == true,
                    editing?.IsArchived ?? false,
                    vals);
                var res = await _model.SaveOptionGroupAsync(group);
                if (!res.Success)
                {
                    errorAlert.Message = res.Error ?? "Không lưu được nhóm tùy chọn.";
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnArchiveOptionGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.ArchiveOptionGroupAsync(id);
    }

    private async void OnRestoreOptionGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.RestoreOptionGroupAsync(id);
    }

    private async void OnDeleteOptionGroupClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: MenuOptionGroupRow row }) return;
        if (await ConfirmDeleteAsync("Xóa nhóm tùy chọn?", $"Nhóm \"{row.Label}\" sẽ bị xóa vĩnh viễn."))
            await _model.DeleteOptionGroupAsync(row.Id);
    }

    private async void OnAddComboClicked(object sender, RoutedEventArgs e)
        => await ShowComboDialogAsync(null);

    private async void OnEditComboClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MenuComboRow row })
            await ShowComboDialogAsync(row.Combo);
    }

    private async Task ShowComboDialogAsync(ComboProduct? editing)
    {
        var activeProducts = _model.GetActiveProducts();
        var activeCategories = _model.GetActiveCategories();

        var nameBox = CreateInput(editing?.Name ?? string.Empty, "Ví dụ: Combo Sáng");
        var priceBox = CreateInput(editing?.Price.ToString("0.##", CultureInfo.InvariantCulture) ?? string.Empty, "55000");
        var orderBox = CreateInput((editing?.SortOrder ?? 0).ToString(CultureInfo.InvariantCulture), "0");
        var availableBox = new CheckBox { Content = "Đang bán combo", IsChecked = editing?.IsAvailable ?? true };

        var firstSlot = editing?.Slots.OrderBy(s => s.SortOrder).FirstOrDefault();
        var slotLabelBox = CreateInput(firstSlot?.Label ?? "Món chính", "Tên slot (vd: Đồ uống)");
        var slotQtyBox = CreateInput((firstSlot?.RequiredQuantity ?? 1).ToString(CultureInfo.InvariantCulture), "1");
        var selectedCatIds = new HashSet<string>(firstSlot?.EligibleCategoryIds ?? [], StringComparer.Ordinal);
        var selectedProdIds = new HashSet<string>(firstSlot?.EligibleProductIds ?? [], StringComparer.Ordinal);

        var catsPanel = new StackPanel { Spacing = 4 };
        foreach (var cat in activeCategories)
        {
            var cb = new CheckBox { Content = cat.Name, IsChecked = selectedCatIds.Contains(cat.Id) };
            cb.Checked += (_, _) => selectedCatIds.Add(cat.Id);
            cb.Unchecked += (_, _) => selectedCatIds.Remove(cat.Id);
            catsPanel.Children.Add(cb);
        }

        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 10, MinWidth = 440 };
        content.Children.Add(new PosField { Label = "Tên combo *", FieldContent = nameBox });
        content.Children.Add(new PosField { Label = "Giá combo (VND) *", FieldContent = priceBox });
        content.Children.Add(new PosField { Label = "Thứ tự", FieldContent = orderBox });
        content.Children.Add(availableBox);
        content.Children.Add(new PosField { Label = "Slot 1 — Tên slot *", FieldContent = slotLabelBox });
        content.Children.Add(new PosField { Label = "Số lượng chọn trong slot *", FieldContent = slotQtyBox });
        if (activeCategories.Count > 0)
            content.Children.Add(new PosField { Label = "Danh mục áp dụng cho slot 1", FieldContent = catsPanel });
        else if (activeProducts.Count > 0)
        {
            var prodsPanel = new StackPanel { Spacing = 4 };
            foreach (var prod in activeProducts.Take(10))
            {
                var cb = new CheckBox { Content = prod.Name, IsChecked = selectedProdIds.Contains(prod.Id) };
                cb.Checked += (_, _) => selectedProdIds.Add(prod.Id);
                cb.Unchecked += (_, _) => selectedProdIds.Remove(prod.Id);
                prodsPanel.Children.Add(cb);
            }
            content.Children.Add(new PosField { Label = "Món áp dụng cho slot 1", FieldContent = prodsPanel });
        }
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? "Thêm combo mới" : $"Sửa combo · {editing.Name}",
            Content = new ScrollViewer { MaxHeight = 520, Content = content },
            PrimaryButtonText = "Lưu combo",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (!decimal.TryParse(priceBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0m)
                {
                    errorAlert.Message = "Giá combo không hợp lệ.";
                    args.Cancel = true;
                    return;
                }
                if (!int.TryParse(slotQtyBox.Text, out var qty) || qty <= 0)
                {
                    errorAlert.Message = "Số lượng slot phải lớn hơn 0.";
                    args.Cancel = true;
                    return;
                }
                var sort = int.TryParse(orderBox.Text, out var parsedSort) ? parsedSort : 0;
                var slots = new List<ComboSlot>
                {
                    new(firstSlot?.Id ?? Guid.NewGuid().ToString("N"), slotLabelBox.Text ?? string.Empty, qty, 0,
                        selectedProdIds.ToList(), selectedCatIds.ToList(),
                        firstSlot?.AllowProductOptions ?? true, firstSlot?.AllowProductSurcharge ?? false,
                        firstSlot?.ProductSurcharge ?? 0m, firstSlot?.AllowOptionSurcharges ?? false)
                };
                if (editing is not null && editing.Slots.Count > 1)
                    slots.AddRange(editing.Slots.OrderBy(s => s.SortOrder).Skip(1));

                var combo = new ComboProduct(
                    editing?.Id ?? string.Empty,
                    nameBox.Text ?? string.Empty,
                    price,
                    sort,
                    availableBox.IsChecked == true,
                    editing?.IsArchived ?? false,
                    slots);
                var res = await _model.SaveComboAsync(combo);
                if (!res.Success)
                {
                    errorAlert.Message = res.Error ?? "Không lưu được combo.";
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnToggleComboAvailableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MenuComboRow row })
            await _model.ToggleComboAvailableAsync(row.Id, !row.IsAvailable);
    }

    private async void OnArchiveComboClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.ArchiveComboAsync(id);
    }

    private async void OnRestoreComboClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.RestoreComboAsync(id);
    }

    private async void OnDeleteComboClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: MenuComboRow row }) return;
        if (await ConfirmDeleteAsync("Xóa combo?", $"Combo \"{row.Name}\" sẽ bị xóa vĩnh viễn."))
            await _model.DeleteComboAsync(row.Id);
    }

    private async void OnBulkOptionsClicked(object sender, RoutedEventArgs e)
    {
        var activeProducts = _model.GetActiveProducts();
        var optionGroups = _model.GetAvailableOptionGroups();
        var selectedProducts = new HashSet<string>(StringComparer.Ordinal);
        var selectedGroups = new HashSet<string>(StringComparer.Ordinal);
        var requiredByGroup = new Dictionary<string, bool>(StringComparer.Ordinal);

        var modeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        modeCombo.Items.Add(new ComboBoxItem { Content = "Áp thêm tùy chọn vào các món đã chọn", Tag = "add" });
        modeCombo.Items.Add(new ComboBoxItem { Content = "Gỡ tùy chọn khỏi các món đã chọn", Tag = "remove" });
        modeCombo.SelectedIndex = 0;

        var prodsPanel = new StackPanel { Spacing = 4 };
        foreach (var p in activeProducts)
        {
            var cb = new CheckBox { Content = $"{p.Name} ({p.Category})" };
            cb.Checked += (_, _) => selectedProducts.Add(p.Id);
            cb.Unchecked += (_, _) => selectedProducts.Remove(p.Id);
            prodsPanel.Children.Add(cb);
        }

        var groupsPanel = new StackPanel { Spacing = 4 };
        foreach (var g in optionGroups)
        {
            var cb = new CheckBox { Content = g.Label };
            var reqCb = new CheckBox { Content = "Bắt buộc" };
            cb.Checked += (_, _) => selectedGroups.Add(g.Id);
            cb.Unchecked += (_, _) => selectedGroups.Remove(g.Id);
            reqCb.Checked += (_, _) => requiredByGroup[g.Id] = true;
            reqCb.Unchecked += (_, _) => requiredByGroup[g.Id] = false;
            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.Children.Add(cb);
            Grid.SetColumn(reqCb, 1);
            grid.Children.Add(reqCb);
            groupsPanel.Children.Add(grid);
        }

        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 10, MinWidth = 440 };
        content.Children.Add(new PosField { Label = "Chế độ thao tác", FieldContent = modeCombo });
        content.Children.Add(new PosField { Label = "Chọn món", FieldContent = prodsPanel });
        content.Children.Add(new PosField { Label = "Chọn nhóm tùy chọn", FieldContent = groupsPanel });
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = "Áp tùy chọn hàng loạt",
            Content = new ScrollViewer { MaxHeight = 520, Content = content },
            PrimaryButtonText = "Áp dụng",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var remove = (modeCombo.SelectedItem as ComboBoxItem)?.Tag as string == "remove";
                var res = await _model.ApplyBulkOptionsAsync(selectedProducts, selectedGroups, requiredByGroup, remove);
                if (!res.Success)
                {
                    errorAlert.Message = res.Error ?? "Thao tác thất bại.";
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async Task<bool> ConfirmDeleteAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Xóa vĩnh viễn",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static TextBox CreateInput(string text, string placeholder) => new()
    {
        Text = text,
        PlaceholderText = placeholder,
        Style = (Style)Application.Current.Resources["PosCompactInputStyle"]
    };
}
