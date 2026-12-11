using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class OrderScreenPage : UserControl
{
    private readonly OrderScreenViewModel _viewModel;
    private OrderScreenModel _model => _viewModel.Model;
    private bool _suppressLocationChange;

    public OrderScreenPage(OrderScreenViewModel viewModel)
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

    private async void OnServiceLocationSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressLocationChange) return;
        if (ServiceLocationCombo.SelectedItem is ServiceLocationItem item)
        {
            var currentKey = await _model.SelectedServiceLocationKey.Value();
            if (string.Equals(item.Key, currentKey, StringComparison.Ordinal)) return;

            _suppressLocationChange = true;
            try
            {
                await _model.SelectServiceLocationAsync(item.Key);
            }
            finally
            {
                _suppressLocationChange = false;
            }
        }
    }

    private async void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        => await _model.SetSearchQueryAsync(ProductSearchBox.Text ?? string.Empty);

    private async void OnCategorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryFilterCombo.SelectedItem is CategoryFilterItem item)
            await _model.SetSelectedCategoryIdAsync(item.Id);
    }

    private async void OnProductTileClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ProductTileItem tile }) return;
        var prompts = _model.GetOptionPromptsForProduct(tile.Id);
        if (prompts.Count == 0)
        {
            await _model.AddDirectProductAsync(tile.Product);
            return;
        }

        await ShowOptionDialogAsync(tile.Product, prompts);
    }

    private async Task ShowOptionDialogAsync(Product product, IReadOnlyList<ProductOptionGroupPrompt> prompts)
    {
        var selectedByGroup = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var prompt in prompts)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (prompt.Group.Mode == OptionSelectionMode.Single && prompt.Choices.Count > 0)
            {
                set.Add(prompt.Choices[0].Id);
            }
            selectedByGroup[prompt.Group.Id] = set;
        }

        var resources = Application.Current.Resources;
        var primaryStyle = (Style)resources["PosPrimaryButtonStyle"];
        var outlineStyle = (Style)resources["PosOutlineButtonStyle"];
        var sandBrush = (Microsoft.UI.Xaml.Media.Brush)resources["BackgroundBrush"];
        var borderBrush = (Microsoft.UI.Xaml.Media.Brush)resources["BorderBrush"];
        var foregroundBrush = (Microsoft.UI.Xaml.Media.Brush)resources["ForegroundBrush"];
        var mutedForegroundBrush = (Microsoft.UI.Xaml.Media.Brush)resources["MutedForegroundBrush"];
        var dialogInputStyle = (Style)resources["PosDialogInputStyle"];

        var quantity = 1;
        ContentDialog? dialog = null;

        decimal ComputeTotal()
        {
            var unit = product.Price;
            foreach (var prompt in prompts)
            {
                var ids = selectedByGroup[prompt.Group.Id];
                foreach (var choice in prompt.Choices)
                {
                    if (ids.Contains(choice.Id))
                    {
                        unit += choice.PriceAdjustment;
                    }
                }
            }
            return unit * quantity;
        }

        void UpdatePrimaryLabel()
        {
            if (dialog is not null)
            {
                dialog.PrimaryButtonText = $"Thêm vào giỏ · {Money.Format(ComputeTotal())}";
            }
        }

        void ApplyChoiceStyle(Button btn, bool selected)
        {
            if (selected)
            {
                btn.Style = primaryStyle;
                btn.ClearValue(Control.BackgroundProperty);
            }
            else
            {
                btn.Style = outlineStyle;
                btn.Background = sandBrush;
            }
        }

        var container = new StackPanel { Spacing = 14, MinWidth = 420 };
        var errorText = new TextBlock
        {
            Foreground = (Microsoft.UI.Xaml.Media.Brush)resources["DestructiveTextBrush"],
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed
        };

        foreach (var prompt in prompts)
        {
            var groupPanel = new StackPanel { Spacing = 8 };
            var ruleHint = prompt.Group.Mode == OptionSelectionMode.Single
                ? $"{prompt.Group.Label} (chọn 1)"
                : $"{prompt.Group.Label} (tối thiểu {prompt.Group.MinSelections}, tối đa {prompt.Group.MaxSelections})";
            groupPanel.Children.Add(new TextBlock
            {
                Text = ruleHint,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                Foreground = foregroundBrush
            });

            var choiceGrid = new Grid { ColumnSpacing = 8, RowSpacing = 8 };
            choiceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            choiceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var rowCount = (prompt.Choices.Count + 1) / 2;
            for (var r = 0; r < rowCount; r++)
            {
                choiceGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            var groupId = prompt.Group.Id;
            var groupMode = prompt.Group.Mode;
            var groupButtons = new List<(string Id, Button Button)>();

            for (var i = 0; i < prompt.Choices.Count; i++)
            {
                var choice = prompt.Choices[i];
                var valueId = choice.Id;
                var pillContent = new Grid { ColumnSpacing = 6 };
                pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                pillContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var titleBlock = new TextBlock
                {
                    Text = choice.Label,
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(titleBlock, 0);
                pillContent.Children.Add(titleBlock);

                if (choice.PriceAdjustment != 0m)
                {
                    var deltaBlock = new TextBlock
                    {
                        Text = choice.PriceAdjustment > 0m
                            ? $"+{Money.Format(choice.PriceAdjustment)}"
                            : Money.Format(choice.PriceAdjustment),
                        FontSize = 11,
                        Opacity = 0.85,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(deltaBlock, 1);
                    pillContent.Children.Add(deltaBlock);
                }

                var btn = new Button
                {
                    Content = pillContent,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    MinHeight = 36,
                    Padding = new Thickness(10, 6, 10, 6)
                };
                ApplyChoiceStyle(btn, selectedByGroup[groupId].Contains(valueId));

                btn.Click += (_, _) =>
                {
                    errorText.Visibility = Visibility.Collapsed;
                    if (groupMode == OptionSelectionMode.Single)
                    {
                        selectedByGroup[groupId].Clear();
                        selectedByGroup[groupId].Add(valueId);
                        foreach (var pair in groupButtons)
                        {
                            ApplyChoiceStyle(pair.Button, string.Equals(pair.Id, valueId, StringComparison.Ordinal));
                        }
                    }
                    else
                    {
                        if (!selectedByGroup[groupId].Add(valueId))
                        {
                            selectedByGroup[groupId].Remove(valueId);
                        }
                        ApplyChoiceStyle(btn, selectedByGroup[groupId].Contains(valueId));
                    }

                    UpdatePrimaryLabel();
                };

                Grid.SetRow(btn, i / 2);
                Grid.SetColumn(btn, i % 2);
                choiceGrid.Children.Add(btn);
                groupButtons.Add((valueId, btn));
            }

            groupPanel.Children.Add(choiceGrid);
            container.Children.Add(groupPanel);
        }

        var noteGroup = new StackPanel { Spacing = 4 };
        noteGroup.Children.Add(new TextBlock
        {
            Text = "Ghi chú món",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = foregroundBrush
        });
        var noteBox = new TextBox
        {
            Style = dialogInputStyle,
            PlaceholderText = "Ít đá, ít đường..."
        };
        noteGroup.Children.Add(noteBox);
        container.Children.Add(noteGroup);

        var qtyGroup = new StackPanel { Spacing = 4 };
        qtyGroup.Children.Add(new TextBlock
        {
            Text = "Số lượng",
            FontSize = 12,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = foregroundBrush
        });
        var qtyValueText = new TextBlock
        {
            Text = quantity.ToString(),
            FontSize = 13,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = foregroundBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var decBtn = new Button
        {
            Content = "-",
            Style = outlineStyle,
            Background = sandBrush,
            Width = 32,
            Height = 32,
            MinHeight = 32,
            Padding = new Thickness(0)
        };
        var incBtn = new Button
        {
            Content = "+",
            Style = outlineStyle,
            Background = sandBrush,
            Width = 32,
            Height = 32,
            MinHeight = 32,
            Padding = new Thickness(0)
        };
        decBtn.Click += (_, _) =>
        {
            if (quantity <= 1) return;
            quantity--;
            qtyValueText.Text = quantity.ToString();
            UpdatePrimaryLabel();
        };
        incBtn.Click += (_, _) =>
        {
            if (quantity >= 99) return;
            quantity++;
            qtyValueText.Text = quantity.ToString();
            UpdatePrimaryLabel();
        };

        var qtyBadge = new Border
        {
            Background = sandBrush,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            MinWidth = 44,
            Height = 32,
            Child = qtyValueText
        };
        var qtyRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        qtyRow.Children.Add(decBtn);
        qtyRow.Children.Add(qtyBadge);
        qtyRow.Children.Add(incBtn);
        qtyRow.Children.Add(new TextBlock
        {
            Text = $"{Money.Format(product.Price)} / phần",
            FontSize = 12,
            Foreground = mutedForegroundBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        });
        qtyGroup.Children.Add(qtyRow);
        container.Children.Add(qtyGroup);
        container.Children.Add(errorText);

        dialog = new ContentDialog
        {
            Title = $"{product.Name} · {Money.Format(product.Price)}",
            Content = container,
            PrimaryButtonText = $"Thêm vào giỏ · {Money.Format(ComputeTotal())}",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += (_, args) =>
        {
            foreach (var prompt in prompts)
            {
                var count = selectedByGroup[prompt.Group.Id].Count;
                if (prompt.Group.Mode == OptionSelectionMode.Single && count != 1)
                {
                    errorText.Text = $"Vui lòng chọn {prompt.Group.Label}.";
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }
                if (prompt.Group.Mode == OptionSelectionMode.Multiple &&
                    (count < prompt.Group.MinSelections || (prompt.Group.MaxSelections > 0 && count > prompt.Group.MaxSelections)))
                {
                    errorText.Text = $"Nhóm {prompt.Group.Label} yêu cầu chọn từ {prompt.Group.MinSelections} đến {prompt.Group.MaxSelections}.";
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }
            }
        };

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary) return;

        var selectedOptions = new List<CartSelectedOption>();
        foreach (var prompt in prompts)
        {
            var ids = selectedByGroup[prompt.Group.Id];
            foreach (var choice in prompt.Choices.Where(c => ids.Contains(c.Id)))
            {
                selectedOptions.Add(new CartSelectedOption(
                    prompt.Group.Id,
                    prompt.Group.Label,
                    choice.Id,
                    choice.Label,
                    choice.PriceAdjustment));
            }
        }

        await _model.AddConfiguredProductAsync(product, selectedOptions, noteBox.Text ?? string.Empty, quantity);
    }

    private async void OnIncrementLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int index })
            await _model.IncrementLineAsync(index);
    }

    private async void OnDecrementLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int index })
            await _model.DecrementLineAsync(index);
    }

    private async void OnRemoveLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: int index })
            await _model.RemoveLineAsync(index);
    }

    private async void OnCheckoutClicked(object sender, RoutedEventArgs e)
    {
        await _model.OpenCheckoutAsync();
    }
}
