using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Pos.Core;

namespace Pos.WebDemo;

public sealed partial class MainPage : UserControl
{
    private DemoWorkspace _demo = new();
    private string _selectedCategory = "__all__";
    private string _searchQuery = string.Empty;
    private PaymentMethod _paymentMethod = PaymentMethod.Cash;
    private decimal _tendered;

    public MainPage()
    {
        InitializeComponent();
        InitDropdowns();
        RefreshAll();
    }

    private void InitDropdowns()
    {
        ServiceCombo.Items.Clear();
        ServiceCombo.Items.Add(new ComboBoxItem { Content = "Tại chỗ", Tag = "dinein" });
        ServiceCombo.Items.Add(new ComboBoxItem { Content = "Mang đi", Tag = "takeaway" });
        foreach (var table in _demo.Tables)
        {
            ServiceCombo.Items.Add(new ComboBoxItem { Content = $"{table.AreaName} · {table.TableName}", Tag = table.TableId });
        }
        ServiceCombo.SelectedIndex = 0;

        CategoryCombo.Items.Clear();
        CategoryCombo.Items.Add(new ComboBoxItem { Content = "Tất cả danh mục", Tag = "__all__" });
        foreach (var cat in _demo.Catalog.Select(c => c.Product.Category).Distinct())
        {
            CategoryCombo.Items.Add(new ComboBoxItem { Content = cat, Tag = cat });
        }
        CategoryCombo.SelectedIndex = 0;
    }

    private void RefreshAll()
    {
        RefreshCatalog();
        RefreshCart();
        RefreshCheckoutSummary();
        RefreshOrdersAndBills();
        RefreshReports();
    }

    private void RefreshCatalog()
    {
        var items = _demo.Catalog.Where(entry =>
        {
            if (_selectedCategory != "__all__" && entry.Product.Category != _selectedCategory) return false;
            if (!string.IsNullOrWhiteSpace(_searchQuery)
                && !entry.Product.Name.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                && !entry.Product.Category.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return true;
        }).ToList();

        ProductsRepeater.ItemsSource = items;
    }

    private void RefreshCart()
    {
        var cart = _demo.Cart;
        CartMetaText.Text = $"{ServiceModes.Label(cart)} · {cart.ItemCount} món";
        CartEmptyPanel.Visibility = cart.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        CartScroll.Visibility = cart.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        SaveBillBtn.IsEnabled = !cart.IsEmpty;
        GoCheckoutBtn.IsEnabled = !cart.IsEmpty;

        CartLinesPanel.Children.Clear();
        foreach (var lineItem in cart.Lines.ToList())
        {
            var line = lineItem;
            var card = new Border
            {
                BorderBrush = (Brush)Application.Current.Resources["BorderBrush"],
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(4, 8, 4, 8)
            };

            var stack = new StackPanel { Spacing = 4 };
            var head = new Grid { ColumnSpacing = 8 };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel { Spacing = 2 };
            info.Children.Add(new TextBlock
            {
                Text = line.Product.Name,
                FontSize = 13,
                Foreground = (Brush)Application.Current.Resources["ForegroundBrush"],
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap
            });

            if (line.SelectedOptions.Count > 0)
            {
                info.Children.Add(new TextBlock
                {
                    Text = string.Join(", ", line.SelectedOptions.Select(o => o.ValueLabel)),
                    FontSize = 11,
                    Foreground = (Brush)Application.Current.Resources["MutedForegroundBrush"],
                    TextWrapping = TextWrapping.Wrap
                });
            }
            if (!string.IsNullOrWhiteSpace(line.Note))
            {
                info.Children.Add(new TextBlock
                {
                    Text = $"Ghi chú: {line.Note}",
                    FontSize = 11,
                    Foreground = (Brush)Application.Current.Resources["MutedForegroundBrush"],
                    TextWrapping = TextWrapping.Wrap
                });
            }

            var priceBlock = new TextBlock
            {
                Text = Money.Format(line.LineTotal),
                FontFamily = (FontFamily)Application.Current.Resources["PosMonoSemiBoldFontFamily"],
                FontSize = 13,
                Foreground = (Brush)Application.Current.Resources["ForegroundBrush"],
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Top
            };

            Grid.SetColumn(info, 0);
            Grid.SetColumn(priceBlock, 1);
            head.Children.Add(info);
            head.Children.Add(priceBlock);

            var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var decBtn = new Button
            {
                Content = "-",
                Style = (Style)Application.Current.Resources["PosOutlineButtonStyle"],
                MinHeight = 26,
                Padding = new Thickness(8, 2, 8, 2)
            };
            decBtn.Click += (_, _) =>
            {
                _demo.Cart.Change(line, -1);
                RefreshCart();
                RefreshCheckoutSummary();
            };

            var qtyText = new TextBlock
            {
                Text = line.Quantity.ToString(),
                FontFamily = (FontFamily)Application.Current.Resources["PosMonoSemiBoldFontFamily"],
                FontSize = 12,
                Foreground = (Brush)Application.Current.Resources["ForegroundBrush"],
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 22,
                TextAlignment = TextAlignment.Center
            };

            var incBtn = new Button
            {
                Content = "+",
                Style = (Style)Application.Current.Resources["PosOutlineButtonStyle"],
                MinHeight = 26,
                Padding = new Thickness(8, 2, 8, 2)
            };
            incBtn.Click += (_, _) =>
            {
                _demo.Cart.Change(line, 1);
                RefreshCart();
                RefreshCheckoutSummary();
            };

            var delBtn = new Button
            {
                Content = "Xóa",
                Style = (Style)Application.Current.Resources["PosGhostButtonStyle"],
                MinHeight = 26,
                Padding = new Thickness(8, 2, 8, 2)
            };
            delBtn.Click += (_, _) =>
            {
                _demo.Cart.Change(line, -line.Quantity);
                RefreshCart();
                RefreshCheckoutSummary();
            };

            controls.Children.Add(decBtn);
            controls.Children.Add(qtyText);
            controls.Children.Add(incBtn);
            controls.Children.Add(delBtn);

            stack.Children.Add(head);
            stack.Children.Add(controls);
            card.Child = stack;
            CartLinesPanel.Children.Add(card);
        }

        SubtotalText.Text = Money.Format(cart.Subtotal);
        VatRowGrid.Visibility = cart.VatRate > 0m ? Visibility.Visible : Visibility.Collapsed;
        VatLabelText.Text = cart.VatMode == VatPricingMode.TaxInclusive
            ? $"Đã gồm VAT {cart.VatRate * 100m:0}%"
            : $"VAT {cart.VatRate * 100m:0}%";
        VatValueText.Text = Money.Format(cart.Tax);
        TotalText.Text = Money.Format(cart.Total);
    }

    private void RefreshCheckoutSummary()
    {
        var cart = _demo.Cart;
        CheckoutSummaryLines.Children.Clear();
        if (cart.IsEmpty)
        {
            CheckoutSummaryLines.Children.Add(new TextBlock
            {
                Text = "Chưa có món trong giỏ. Quay lại mục Bán hàng hoặc chọn Bill đang mở.",
                Style = (Style)Application.Current.Resources["PosFieldDescriptionStyle"]
            });
        }
        else
        {
            foreach (var line in cart.Lines)
            {
                var row = new Grid();
                row.Children.Add(new TextBlock
                {
                    Text = $"{line.Quantity}× {line.Product.Name}",
                    FontSize = 13,
                    Foreground = (Brush)Application.Current.Resources["ForegroundBrush"]
                });
                row.Children.Add(new TextBlock
                {
                    Text = Money.Format(line.LineTotal),
                    FontFamily = (FontFamily)Application.Current.Resources["PosMonoSemiBoldFontFamily"],
                    FontSize = 13,
                    Foreground = (Brush)Application.Current.Resources["ForegroundBrush"],
                    HorizontalAlignment = HorizontalAlignment.Right
                });
                CheckoutSummaryLines.Children.Add(row);
            }
        }

        CheckoutTotalText.Text = Money.Format(cart.Total);
        if (_tendered == 0m && !cart.IsEmpty)
            _tendered = cart.Total;

        TenderedText.Text = Money.Format(_tendered);
        var change = Math.Max(0m, _tendered - cart.Total);
        ChangeDueText.Text = Money.Format(change);
        CompletePaymentBtn.IsEnabled = !cart.IsEmpty;
    }

    private void RefreshOrdersAndBills()
    {
        OpenBillsPanel.Children.Clear();
        if (_demo.OpenBills.Count == 0)
        {
            OpenBillsPanel.Children.Add(new TextBlock
            {
                Text = "Chưa có bill đang mở nào. Bấm Lưu bill ở màn Bán hàng để tạo.",
                Style = (Style)Application.Current.Resources["PosFieldDescriptionStyle"]
            });
        }
        else
        {
            foreach (var bill in _demo.OpenBills)
            {
                var captured = bill;
                var border = new Border { Style = (Style)Application.Current.Resources["PosSecondaryPanelStyle"] };
                var stack = new StackPanel { Spacing = 6 };
                stack.Children.Add(new TextBlock { Text = $"{bill.OrderCode} · {bill.ServiceLabel}", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 13 });
                stack.Children.Add(new TextBlock { Text = $"{bill.SummaryText} · {bill.TotalFormatted}", FontSize = 12, Foreground = (Brush)Application.Current.Resources["MutedForegroundBrush"] });
                var openBtn = new Button { Content = "Mở lại vào giỏ", Style = (Style)Application.Current.Resources["PosOutlineButtonStyle"] };
                openBtn.Click += (_, _) =>
                {
                    _demo.LoadBillIntoCart(captured);
                    _tendered = _demo.Cart.Total;
                    RefreshCart();
                    RefreshCheckoutSummary();
                    SelectNav("sales");
                };
                stack.Children.Add(openBtn);
                border.Child = stack;
                OpenBillsPanel.Children.Add(border);
            }
        }

        CompletedOrdersPanel.Children.Clear();
        foreach (var entry in _demo.CompletedOrders)
        {
            var captured = entry;
            var border = new Border { Style = (Style)Application.Current.Resources["PosSecondaryPanelStyle"] };
            var stack = new StackPanel { Spacing = 6 };
            stack.Children.Add(new TextBlock { Text = $"{entry.Order.Code} · {entry.TotalFormatted}", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 13 });
            stack.Children.Add(new TextBlock { Text = $"{entry.TimeText} · {entry.MethodLabel} · {entry.SummaryText}", FontSize = 12, Foreground = (Brush)Application.Current.Resources["MutedForegroundBrush"] });
            var viewBtn = new Button { Content = "Xem bill nhiệt", Style = (Style)Application.Current.Resources["PosOutlineButtonStyle"] };
            viewBtn.Click += async (_, _) => await ShowReceiptDialogAsync(captured.Order.Code, captured.ReceiptText);
            stack.Children.Add(viewBtn);
            border.Child = stack;
            CompletedOrdersPanel.Children.Add(border);
        }
    }

    private void RefreshReports()
    {
        RepCountText.Text = _demo.CompletedOrders.Count.ToString();
        RepRevenueText.Text = Money.Format(_demo.TotalRevenue);
        RepCashText.Text = Money.Format(_demo.CashRevenue);
        RepQrText.Text = Money.Format(_demo.QrRevenue);
    }

    private async void OnProductClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DemoCatalogEntry entry }) return;
        SalesStatusText.Visibility = Visibility.Collapsed;

        var dialog = new ContentDialog
        {
            Title = entry.Product.Name,
            PrimaryButtonText = "Thêm vào giỏ",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        var root = new StackPanel { Spacing = 10 };
        root.Children.Add(new TextBlock
        {
            Text = $"Giá gốc: {entry.PriceFormatted}",
            FontFamily = (FontFamily)Application.Current.Resources["PosMonoSemiBoldFontFamily"],
            FontSize = 13,
            Foreground = (Brush)Application.Current.Resources["PrimaryBrush"]
        });

        var radioSelections = new Dictionary<string, MenuOptionValue>();
        var checkSelections = new List<(MenuOptionValue Val, CheckBox Box)>();

        foreach (var group in entry.OptionGroups)
        {
            var box = new Border { Style = (Style)Application.Current.Resources["PosSecondaryPanelStyle"] };
            var gStack = new StackPanel { Spacing = 6 };
            gStack.Children.Add(new TextBlock
            {
                Text = group.Mode == OptionSelectionMode.Single ? $"{group.Label} (chọn 1)" : $"{group.Label} (tối đa {group.MaxSelections})",
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            });

            if (group.Mode == OptionSelectionMode.Single)
            {
                foreach (var val in group.Values)
                {
                    var rb = new RadioButton
                    {
                        GroupName = group.Id,
                        Content = val.PriceAdjustment == 0m ? val.Label : $"{val.Label} (+{Money.Format(val.PriceAdjustment)})",
                        IsChecked = val.IsDefault || val == group.Values[0] && !group.Values.Any(v => v.IsDefault)
                    };
                    if (rb.IsChecked == true) radioSelections[group.Id] = val;
                    var capturedVal = val;
                    var capturedGroup = group;
                    rb.Checked += (_, _) => radioSelections[capturedGroup.Id] = capturedVal;
                    gStack.Children.Add(rb);
                }
            }
            else
            {
                foreach (var val in group.Values)
                {
                    var cb = new CheckBox
                    {
                        Content = val.PriceAdjustment == 0m ? val.Label : $"{val.Label} (+{Money.Format(val.PriceAdjustment)})"
                    };
                    checkSelections.Add((val, cb));
                    gStack.Children.Add(cb);
                }
            }

            box.Child = gStack;
            root.Children.Add(box);
        }

        var noteBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosDialogInputStyle"],
            PlaceholderText = "Ghi chú (vd: ít đường, để riêng đá...)"
        };
        root.Children.Add(noteBox);

        dialog.Content = root;
        var res = await dialog.ShowAsync();
        if (res != ContentDialogResult.Primary) return;

        var selected = new List<CartSelectedOption>();
        foreach (var group in entry.OptionGroups)
        {
            if (group.Mode == OptionSelectionMode.Single && radioSelections.TryGetValue(group.Id, out var chosen))
            {
                selected.Add(new CartSelectedOption(group.Id, group.Label, chosen.Id, chosen.Label, chosen.PriceAdjustment));
            }
            else if (group.Mode == OptionSelectionMode.Multiple)
            {
                foreach (var (val, cb) in checkSelections.Where(c => group.Values.Contains(c.Val) && c.Box.IsChecked == true).Take(group.MaxSelections))
                {
                    selected.Add(new CartSelectedOption(group.Id, group.Label, val.Id, val.Label, val.PriceAdjustment));
                }
            }
        }

        _demo.Cart.AddConfigured(entry.Product, selected, noteBox.Text);
        _tendered = _demo.Cart.Total;
        RefreshCart();
        RefreshCheckoutSummary();
    }

    private async Task ShowReceiptDialogAsync(string titleCode, string receiptText)
    {
        var dialog = new ContentDialog
        {
            Title = $"Hóa đơn · {titleCode}",
            CloseButtonText = "Đóng",
            XamlRoot = XamlRoot,
            Content = new Border
            {
                Style = (Style)Application.Current.Resources["PosSecondaryPanelStyle"],
                Child = new TextBlock
                {
                    Text = receiptText,
                    FontFamily = (FontFamily)Application.Current.Resources["PosMonoFontFamily"],
                    FontSize = 12,
                    Foreground = (Brush)Application.Current.Resources["ForegroundBrush"],
                    TextWrapping = TextWrapping.NoWrap
                }
            }
        };
        await dialog.ShowAsync();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is NavigationViewItem item && item.Tag is string tag)
        {
            SwitchView(tag);
        }
    }

    private void SelectNav(string tag)
    {
        foreach (var item in DemoNavView.MenuItems.OfType<NavigationViewItem>())
        {
            if (item.Tag as string == tag)
            {
                DemoNavView.SelectedItem = item;
                break;
            }
        }
        SwitchView(tag);
    }

    private void SwitchView(string tag)
    {
        SalesView.Visibility = tag == "sales" ? Visibility.Visible : Visibility.Collapsed;
        CheckoutView.Visibility = tag == "checkout" ? Visibility.Visible : Visibility.Collapsed;
        OrdersView.Visibility = tag == "orders" ? Visibility.Visible : Visibility.Collapsed;
        ReportsView.Visibility = tag == "reports" ? Visibility.Visible : Visibility.Collapsed;

        if (tag == "checkout") RefreshCheckoutSummary();
        if (tag == "orders") RefreshOrdersAndBills();
        if (tag == "reports") RefreshReports();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = SearchBox.Text ?? string.Empty;
        RefreshCatalog();
    }

    private void OnCategoryChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryCombo.SelectedItem is ComboBoxItem item && item.Tag is string cat)
        {
            _selectedCategory = cat;
            RefreshCatalog();
        }
    }

    private void OnServiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ServiceCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string key) return;
        if (key == "takeaway")
            _demo.Cart.ApplyServiceMode(SalesChannel.Takeaway, null);
        else if (key == "dinein")
            _demo.Cart.ApplyServiceMode(SalesChannel.DineIn, null);
        else
        {
            var table = _demo.Tables.FirstOrDefault(t => t.TableId == key);
            _demo.Cart.ApplyServiceMode(SalesChannel.DineIn, table);
        }
        RefreshCart();
    }

    private void OnVatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (VatCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string mode) return;
        switch (mode)
        {
            case "inc8":
                _demo.Cart.SetVatPolicy(new VatPolicy(0.08m, VatPricingMode.TaxInclusive, 2));
                break;
            case "exc10":
                _demo.Cart.SetVatPolicy(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, 3));
                break;
            default:
                _demo.Cart.SetVatPolicy(new VatPolicy(0m, VatPricingMode.TaxExclusive, 4));
                break;
        }
        _tendered = _demo.Cart.Total;
        RefreshCart();
        RefreshCheckoutSummary();
    }

    private void OnClearCartClicked(object sender, RoutedEventArgs e)
    {
        _demo.Cart.Clear();
        _tendered = 0m;
        SalesStatusText.Visibility = Visibility.Collapsed;
        RefreshCart();
        RefreshCheckoutSummary();
    }

    private void OnSaveBillClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var bill = _demo.SaveCurrentCartAsBill();
            _tendered = 0m;
            SalesStatusText.Text = $"Đã lưu bill {bill.OrderCode} vào danh sách Bill đang mở.";
            SalesStatusText.Visibility = Visibility.Visible;
            RefreshAll();
        }
        catch (Exception ex)
        {
            SalesStatusText.Text = ex.Message;
            SalesStatusText.Visibility = Visibility.Visible;
        }
    }

    private void OnGoCheckoutClicked(object sender, RoutedEventArgs e)
    {
        _tendered = _demo.Cart.Total;
        CheckoutErrorText.Visibility = Visibility.Collapsed;
        SelectNav("checkout");
    }

    private void OnBackToSalesClicked(object sender, RoutedEventArgs e) => SelectNav("sales");

    private void OnPaymentMethodClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        _paymentMethod = tag == "qr" ? PaymentMethod.QrTransfer : PaymentMethod.Cash;
        PayCashTab.Style = (Style)Application.Current.Resources[_paymentMethod == PaymentMethod.Cash ? "PosTabActiveButtonStyle" : "PosTabInactiveButtonStyle"];
        PayQrTab.Style = (Style)Application.Current.Resources[_paymentMethod == PaymentMethod.QrTransfer ? "PosTabActiveButtonStyle" : "PosTabInactiveButtonStyle"];
        CashPanel.Visibility = _paymentMethod == PaymentMethod.Cash ? Visibility.Visible : Visibility.Collapsed;
        QrPanel.Visibility = _paymentMethod == PaymentMethod.QrTransfer ? Visibility.Visible : Visibility.Collapsed;
        CheckoutErrorText.Visibility = Visibility.Collapsed;
    }

    private void OnExactCashClicked(object sender, RoutedEventArgs e)
    {
        _tendered = _demo.Cart.Total;
        RefreshCheckoutSummary();
    }

    private void OnQuickCashClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && decimal.TryParse(btn.Tag?.ToString(), out var amt))
        {
            _tendered = amt;
            RefreshCheckoutSummary();
        }
    }

    private void OnKeypadClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string digit) return;
        var currentText = ((long)_tendered).ToString();
        if (currentText == "0") currentText = string.Empty;
        var combined = currentText + digit;
        if (combined.Length <= 10 && decimal.TryParse(combined, out var next))
        {
            _tendered = next;
            RefreshCheckoutSummary();
        }
    }

    private void OnBackspaceClicked(object sender, RoutedEventArgs e)
    {
        var currentText = ((long)_tendered).ToString();
        _tendered = currentText.Length <= 1 ? 0m : decimal.Parse(currentText[..^1]);
        RefreshCheckoutSummary();
    }

    private void OnCompletePaymentClicked(object sender, RoutedEventArgs e)
    {
        CheckoutErrorText.Visibility = Visibility.Collapsed;
        try
        {
            var done = _demo.CompleteOrder(_paymentMethod, _tendered);
            _tendered = 0m;
            LastReceiptText.Text = done.ReceiptText;
            ReceiptPreviewCard.Visibility = Visibility.Visible;
            RefreshAll();
        }
        catch (Exception ex)
        {
            CheckoutErrorText.Text = ex.Message;
            CheckoutErrorText.Visibility = Visibility.Visible;
        }
    }

    private void OnResetDemoClicked(object sender, RoutedEventArgs e)
    {
        _demo = new DemoWorkspace();
        _tendered = 0m;
        ReceiptPreviewCard.Visibility = Visibility.Collapsed;
        SalesStatusText.Visibility = Visibility.Collapsed;
        CheckoutErrorText.Visibility = Visibility.Collapsed;
        InitDropdowns();
        RefreshAll();
    }
}
