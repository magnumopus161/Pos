using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Pos.Core;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

/// <summary>
/// Reusable flat-surface order detail dialog (items, combo/options, discounts, conditional VAT,
/// financial corrections, payment lines, e-invoice buyer details and reprint/e-invoice actions).
/// </summary>
public static class OrderDetailDialog
{
    public static async Task ShowAsync(XamlRoot xamlRoot, Order order, IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(xamlRoot);
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(services);

        var auth = services.GetService<IPosSession>();
        var correctionsService = services.GetService<IFinancialCorrectionService>();
        var completionService = services.GetService<IReceiptCompletionService>();
        var printer = services.GetService<IReceiptPrinter>();

        var canReprint = auth?.HasPermission(PosPermission.ReceiptsReprint) ?? true;
        var canIssueInvoice = auth?.HasPermission(PosPermission.InvoicesIssue) ?? false;

        IReadOnlyList<FinancialCorrection> corrections = [];
        if (correctionsService is not null && auth is not null && (
                auth.HasPermission(PosPermission.FinancialCorrectionsView)
                || auth.HasPermission(PosPermission.FinancialCorrect)
                || auth.HasPermission(PosPermission.ReportsHistory)
                || auth.HasPermission(PosPermission.ReportsOrders)))
        {
            try { corrections = await correctionsService.ByOrderAsync(order.Code); }
            catch { corrections = []; }
        }

        OrderCompletionResult? initialCompletion = null;
        if (completionService is not null)
        {
            try { initialCompletion = await completionService.StatusAsync(order); }
            catch { initialCompletion = null; }
        }

        var rootPanel = new StackPanel { Spacing = 14 };

        // Status & metadata summary
        var statusAlert = new PosAlert
        {
            Message = $"Trạng thái: {StatusLabel(order.Status)}",
            Severity = order.Status switch
            {
                OrderStatus.Cancelled => PosAlertSeverity.Destructive,
                OrderStatus.Refunded => PosAlertSeverity.Warning,
                _ => PosAlertSeverity.Positive
            }
        };
        rootPanel.Children.Add(statusAlert);

        var metaBorder = CreateSecondaryCard();
        var metaStack = new StackPanel { Spacing = 6 };
        metaStack.Children.Add(BuildKeyValueRow("Thời gian", order.PlacedAt.ToString("HH:mm · dd/MM/yyyy")));
        metaStack.Children.Add(BuildKeyValueRow("Thu ngân", string.IsNullOrWhiteSpace(order.CashierName) ? "Dữ liệu cũ" : order.CashierName));
        metaStack.Children.Add(BuildKeyValueRow("Thanh toán", order.PaymentSummary));
        metaStack.Children.Add(BuildKeyValueRow("Khách hàng", string.IsNullOrWhiteSpace(order.Customer) ? "Khách lẻ" : order.Customer));
        if (order.ReservationSnapshot is { } reservation)
        {
            metaStack.Children.Add(BuildKeyValueRow("Booking",
                $"{reservation.CustomerName} · {reservation.MaskedPhone} · {reservation.TableName ?? "Chưa gán bàn"}"));
        }
        metaBorder.Child = metaStack;
        rootPanel.Children.Add(metaBorder);

        // Items section
        rootPanel.Children.Add(BuildSectionHeading($"CHI TIẾT MÓN ({order.ItemCount} MÓN)"));
        var itemsBorder = CreateCard();
        var itemsStack = new StackPanel { Spacing = 10 };
        foreach (var item in order.Items)
        {
            itemsStack.Children.Add(BuildOrderItemRow(item));
        }
        itemsBorder.Child = itemsStack;
        rootPanel.Children.Add(itemsBorder);

        if (!string.IsNullOrWhiteSpace(order.Note))
        {
            var noteBorder = CreateSecondaryCard();
            var noteStack = new StackPanel { Spacing = 4 };
            noteStack.Children.Add(new TextBlock
            {
                Text = "Ghi chú đơn",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("MutedForegroundBrush")
            });
            noteStack.Children.Add(new TextBlock
            {
                Text = order.Note,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap
            });
            noteBorder.Child = noteStack;
            rootPanel.Children.Add(noteBorder);
        }

        // Totals breakdown (invariant conditional VAT row)
        var totalsBorder = CreateSecondaryCard();
        var totalsStack = new StackPanel { Spacing = 6 };
        totalsStack.Children.Add(BuildKeyValueRow("Tạm tính", Money.Format(order.Subtotal)));
        foreach (var adj in order.Adjustments)
        {
            totalsStack.Children.Add(BuildKeyValueRow(adj.Label, $"-{Money.Format(adj.Amount)}", Brush("PositiveTextBrush")));
        }
        if (order.DiscountTotal > 0m)
            totalsStack.Children.Add(BuildKeyValueRow("Sau giảm", Money.Format(order.NetSalesSubtotal)));
        if (order.BasePriceSubtotal != order.Subtotal)
            totalsStack.Children.Add(BuildKeyValueRow("Giá niêm yết", Money.Format(order.BasePriceSubtotal)));
        foreach (var charge in order.ServiceCharges)
            totalsStack.Children.Add(BuildKeyValueRow($"Phụ thu · {charge.RuleName}", Money.Format(charge.Amount)));
        if (Vat.ShowTransactionalRow(order.VatRate))
            totalsStack.Children.Add(BuildKeyValueRow(Vat.Label(order.VatRate, order.VatMode), Money.Format(order.Tax)));

        totalsStack.Children.Add(BuildDivider());
        totalsStack.Children.Add(BuildTotalHighlightRow("Gross sale", Money.Format(order.Total)));

        if (corrections.Count > 0)
        {
            foreach (var c in corrections)
                totalsStack.Children.Add(BuildKeyValueRow($"{CorrectionLabel(c.Type)} · {c.Reason}", $"−{Money.Format(c.Amount)}", Brush("DestructiveTextBrush")));
            totalsStack.Children.Add(BuildDivider());
            totalsStack.Children.Add(BuildTotalHighlightRow("Net sale", Money.Format(order.Total - corrections.Sum(x => x.Amount))));
        }

        totalsBorder.Child = totalsStack;
        rootPanel.Children.Add(totalsBorder);

        // Payment lines
        if (order.Payments.Count > 0)
        {
            rootPanel.Children.Add(BuildSectionHeading("CÁC KHOẢN THANH TOÁN"));
            var payBorder = CreateCard();
            var payStack = new StackPanel { Spacing = 8 };
            foreach (var payment in order.Payments)
            {
                var row = new Grid { ColumnSpacing = 8 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel { Spacing = 2 };
                left.Children.Add(new TextBlock { Text = Payment.Label(payment.Method), FontSize = 13, FontWeight = FontWeights.SemiBold });
                left.Children.Add(new TextBlock
                {
                    Text = PaymentDescription(payment),
                    FontSize = 11,
                    Foreground = Brush("MutedForegroundBrush"),
                    TextWrapping = TextWrapping.Wrap
                });

                var amountText = new TextBlock
                {
                    Text = Money.Format(payment.Amount),
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(amountText, 1);
                row.Children.Add(left);
                row.Children.Add(amountText);
                payStack.Children.Add(row);
            }
            payBorder.Child = payStack;
            rootPanel.Children.Add(payBorder);
        }

        // Messages & e-invoice controls
        var printAlert = new PosAlert
        {
            Message = initialCompletion?.PrintJob is null ? null : initialCompletion.PrintStatus,
            Severity = initialCompletion?.PrintJob?.State is PrintJobState.Failed or PrintJobState.Unknown
                ? PosAlertSeverity.Destructive
                : PosAlertSeverity.Positive
        };
        var invoiceAlert = new PosAlert
        {
            Message = initialCompletion?.InvoiceRequest is null ? null : initialCompletion.InvoiceStatus,
            Severity = PosAlertSeverity.Info
        };

        TextBox? buyerNameBox = null;
        TextBox? buyerTaxBox = null;
        TextBox? buyerAddressBox = null;
        TextBox? buyerPhoneBox = null;
        TextBox? buyerEmailBox = null;

        if (canIssueInvoice)
        {
            rootPanel.Children.Add(BuildSectionHeading("THÔNG TIN HÓA ĐƠN ĐIỆN TỬ"));
            var buyerCard = CreateSecondaryCard();
            var buyerStack = new StackPanel { Spacing = 8 };

            buyerNameBox = CreateCompactInput(order.Customer, "Khách lẻ hoặc tên công ty");
            buyerTaxBox = CreateCompactInput(string.Empty, "MST người mua (không bắt buộc)");
            buyerAddressBox = CreateCompactInput(string.Empty, "Địa chỉ (không bắt buộc)");
            buyerPhoneBox = CreateCompactInput(string.Empty, "Số điện thoại (không bắt buộc)");
            buyerEmailBox = CreateCompactInput(string.Empty, "Email nhận HĐĐT (không bắt buộc)");

            buyerStack.Children.Add(new PosField { Label = "Tên/Mã khách HĐĐT", FieldContent = buyerNameBox });
            buyerStack.Children.Add(new PosField { Label = "Mã số thuế", FieldContent = buyerTaxBox });
            buyerStack.Children.Add(new PosField { Label = "Địa chỉ", FieldContent = buyerAddressBox });
            buyerStack.Children.Add(new PosField { Label = "Số điện thoại", FieldContent = buyerPhoneBox });
            buyerStack.Children.Add(new PosField { Label = "Email nhận HĐĐT", FieldContent = buyerEmailBox });
            buyerCard.Child = buyerStack;
            rootPanel.Children.Add(buyerCard);
        }

        rootPanel.Children.Add(printAlert);
        rootPanel.Children.Add(invoiceAlert);

        // E-invoice links & Actions
        var actionPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
        var linksPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        rootPanel.Children.Add(linksPanel);

        void RenderInvoiceRecord(EInvoiceRecord? rec)
        {
            linksPanel.Children.Clear();
            if (rec is null) return;
            if (!string.IsNullOrWhiteSpace(rec.PdfUrl))
            {
                var pdfBtn = new Button { Content = "Mở PDF HĐĐT", Style = Style("PosOutlineButtonStyle") };
                pdfBtn.Click += async (_, _) => await LaunchSafeHttpsUriAsync(rec.PdfUrl);
                linksPanel.Children.Add(pdfBtn);
            }
            if (!string.IsNullOrWhiteSpace(rec.XmlUrl))
            {
                var xmlBtn = new Button { Content = "Mở XML HĐĐT", Style = Style("PosOutlineButtonStyle") };
                xmlBtn.Click += async (_, _) => await LaunchSafeHttpsUriAsync(rec.XmlUrl);
                linksPanel.Children.Add(xmlBtn);
            }
        }

        RenderInvoiceRecord(initialCompletion?.InvoiceRecord);

        if (canIssueInvoice)
        {
            var initialState = initialCompletion?.InvoiceRequest?.State;
            var invoiceButton = new Button
            {
                Style = Style("PosOutlineButtonStyle"),
                Content = initialState is EInvoiceState.Submitting or EInvoiceState.Unknown or EInvoiceState.Failed
                    ? "Kiểm tra lại HĐĐT"
                    : "Phát hành HĐĐT"
            };
            invoiceButton.Click += async (_, _) =>
            {
                invoiceButton.IsEnabled = false;
                try
                {
                    if (completionService is null)
                    {
                        invoiceAlert.Severity = PosAlertSeverity.Warning;
                        invoiceAlert.Message = "Chưa cấu hình dịch vụ HĐĐT.";
                        return;
                    }

                    var name = buyerNameBox?.Text?.Trim() ?? "";
                    var tax = buyerTaxBox?.Text?.Trim() ?? "";
                    var addr = buyerAddressBox?.Text?.Trim() ?? "";
                    var email = buyerEmailBox?.Text?.Trim() ?? "";
                    var phone = buyerPhoneBox?.Text?.Trim() ?? "";
                    var buyer = string.IsNullOrWhiteSpace(name + tax + addr + email + phone)
                        ? new BuyerInfo(Declined: true)
                        : new BuyerInfo(name, tax, addr, email, phone);
                    var res = await completionService.IssueInvoiceAsync(order, buyer);
                    invoiceAlert.Severity = PosAlertSeverity.Info;
                    invoiceAlert.Message = res.InvoiceStatus;
                    RenderInvoiceRecord(res.InvoiceRecord);
                }
                catch (Exception ex)
                {
                    invoiceAlert.Severity = PosAlertSeverity.Destructive;
                    invoiceAlert.Message = $"Không xử lý được HĐĐT: {ex.Message}";
                }
                finally
                {
                    invoiceButton.IsEnabled = true;
                }
            };
            actionPanel.Children.Add(invoiceButton);
        }

        if (canReprint)
        {
            var reprintBtn = new Button
            {
                Style = Style("PosPrimaryButtonStyle"),
                Content = "In lại hóa đơn"
            };
            reprintBtn.Click += async (_, _) =>
            {
                reprintBtn.IsEnabled = false;
                try
                {
                    if (completionService is null)
                    {
                        if (printer is null) throw new InvalidOperationException("Chưa cấu hình máy in.");
                        await printer.PrintAsync(order);
                        printAlert.Severity = PosAlertSeverity.Positive;
                        printAlert.Message = $"Đã in lại hóa đơn {order.Code}.";
                    }
                    else
                    {
                        var result = await completionService.ReprintAsync(order, auth?.User?.Id ?? "", auth?.WorkSession?.Id ?? "");
                        var failed = result.PrintJob?.State is PrintJobState.Failed or PrintJobState.Unknown;
                        printAlert.Severity = failed ? PosAlertSeverity.Destructive : PosAlertSeverity.Positive;
                        printAlert.Message = result.PrintStatus;
                    }
                }
                catch (Exception ex)
                {
                    printAlert.Severity = PosAlertSeverity.Destructive;
                    printAlert.Message = $"Không in được hóa đơn: {ex.Message}";
                }
                finally
                {
                    reprintBtn.IsEnabled = true;
                }
            };
            actionPanel.Children.Add(reprintBtn);
        }

        if (actionPanel.Children.Count > 0)
            rootPanel.Children.Add(actionPanel);

        var scrollViewer = new ScrollViewer
        {
            MaxHeight = 560,
            MinWidth = 480,
            Content = rootPanel
        };

        var dialog = new ContentDialog
        {
            Title = $"Hóa đơn bán hàng · {order.Code}",
            Content = scrollViewer,
            CloseButtonText = "Đóng",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = xamlRoot
        };

        await dialog.ShowAsync();
    }

    private static UIElement BuildOrderItemRow(OrderItem item)
    {
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var qtyBadge = new Border
        {
            Width = 26,
            Height = 26,
            CornerRadius = new CornerRadius(6),
            Background = Brush("SecondaryBrush"),
            VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock
            {
                Text = item.Quantity.ToString(),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };

        var middle = new StackPanel { Spacing = 2 };
        middle.Children.Add(new TextBlock { Text = item.Name, FontSize = 13, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        middle.Children.Add(new TextBlock
        {
            Text = $"{item.Quantity} × {Money.Format(item.UnitPrice)} · Gốc {Money.Format(item.SnapshotBasePrice)}",
            FontSize = 11,
            Foreground = Brush("MutedForegroundBrush")
        });

        if (item.Options.Count > 0)
        {
            var optText = string.Join(" · ", item.Options.Select(o => $"{o.GroupLabel}: {o.ValueLabel} {SignedAdjustment(o.PriceAdjustment)}".Trim()));
            middle.Children.Add(new TextBlock
            {
                Text = optText,
                FontSize = 11,
                Foreground = Brush("MutedForegroundBrush"),
                TextWrapping = TextWrapping.Wrap
            });
        }

        if (item.ComboComponents.Count > 0)
        {
            var comboPanel = new StackPanel { Spacing = 2, Margin = new Thickness(0, 2, 0, 0) };
            foreach (var c in item.ComboComponents)
            {
                var line = $"{c.SlotLabel}: {c.ProductName} {SignedAdjustment(c.PriceAdjustment)}".Trim();
                if (!string.IsNullOrWhiteSpace(c.Note)) line += $" (Ghi chú: {c.Note})";
                comboPanel.Children.Add(new TextBlock
                {
                    Text = line,
                    FontSize = 11,
                    Foreground = Brush("MutedForegroundBrush"),
                    TextWrapping = TextWrapping.Wrap
                });
            }
            middle.Children.Add(comboPanel);
        }

        if (!string.IsNullOrWhiteSpace(item.Note))
        {
            middle.Children.Add(new TextBlock
            {
                Text = $"Ghi chú: {item.Note}",
                FontSize = 11,
                Foreground = Brush("MutedForegroundBrush"),
                TextWrapping = TextWrapping.Wrap
            });
        }

        var lineTotal = new TextBlock
        {
            Text = Money.Format(item.LineTotal),
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Top
        };

        Grid.SetColumn(middle, 1);
        Grid.SetColumn(lineTotal, 2);
        grid.Children.Add(qtyBadge);
        grid.Children.Add(middle);
        grid.Children.Add(lineTotal);
        return grid;
    }

    private static async Task LaunchSafeHttpsUriAsync(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            await Windows.System.Launcher.LaunchUriAsync(uri);
    }

    private static TextBox CreateCompactInput(string initialValue, string placeholder) => new()
    {
        Text = initialValue,
        PlaceholderText = placeholder,
        Style = Style("PosCompactInputStyle")
    };

    private static Border CreateCard() => new()
    {
        Background = Brush("CardBrush"),
        BorderBrush = Brush("BorderBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10),
        Padding = new Thickness(12)
    };

    private static Border CreateSecondaryCard() => new()
    {
        Background = Brush("SecondaryBrush"),
        BorderBrush = Brush("BorderBrush"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12)
    };

    private static Border BuildDivider() => new()
    {
        Height = 1,
        Background = Brush("BorderBrush"),
        Margin = new Thickness(0, 4, 0, 4)
    };

    private static TextBlock BuildSectionHeading(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeights.Bold,
        Foreground = Brush("MutedForegroundBrush")
    };

    private static Grid BuildKeyValueRow(string label, string value, Brush? valueBrush = null)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new TextBlock { Text = label, FontSize = 12, Foreground = Brush("MutedForegroundBrush"), TextWrapping = TextWrapping.Wrap };
        var right = new TextBlock
        {
            Text = value,
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = valueBrush ?? Brush("ForegroundBrush"),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static Grid BuildTotalHighlightRow(string label, string value)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new TextBlock { Text = label, FontSize = 14, FontWeight = FontWeights.Bold };
        var right = new TextBlock { Text = value, FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brush("PrimaryBrush") };
        Grid.SetColumn(right, 1);
        grid.Children.Add(left);
        grid.Children.Add(right);
        return grid;
    }

    private static Brush Brush(string key)
        => (Brush)Application.Current.Resources[key];

    private static Style Style(string key)
        => (Style)Application.Current.Resources[key];

    private static string SignedAdjustment(decimal amount)
        => amount == 0m ? string.Empty : amount > 0m ? $"+{Money.Format(amount)}" : Money.Format(amount);

    private static string StatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Cancelled => "Đã hủy",
        OrderStatus.Refunded => "Đã hoàn tiền",
        _ => "Đã thanh toán"
    };

    private static string CorrectionLabel(FinancialCorrectionType type) => type switch
    {
        FinancialCorrectionType.Void => "Hủy giao dịch",
        FinancialCorrectionType.FullRefund => "Hoàn toàn bộ",
        _ => "Hoàn một phần"
    };

    private static string PaymentDescription(PaymentLine payment)
    {
        if (payment.IsCash) return $"Khách đưa {Money.Format(payment.Tendered)} · Thối {Money.Format(payment.Change)}";
        var source = payment.ConfirmationSource == PaymentConfirmationSource.Manual ? "Xác nhận thủ công" : "Provider xác nhận";
        var details = new List<string> { source };
        if (!string.IsNullOrWhiteSpace(payment.Provider)) details.Add(payment.Provider);
        if (!string.IsNullOrWhiteSpace(payment.Reference)) details.Add($"Mã {payment.Reference}");
        var attempt = payment.Attempts.LastOrDefault();
        if (attempt is not null)
        {
            details.Add(attempt.Status switch
            {
                PaymentAttemptStatus.Pending => "Đang chờ",
                PaymentAttemptStatus.Succeeded => "Thành công",
                PaymentAttemptStatus.Failed => "Thất bại",
                PaymentAttemptStatus.Cancelled => "Đã hủy",
                PaymentAttemptStatus.Expired => "Hết hạn",
                PaymentAttemptStatus.Unknown => "Chưa rõ",
                _ => "Đã tạo"
            });
            if (!string.IsNullOrWhiteSpace(attempt.ProviderTransactionId)) details.Add($"GD {attempt.ProviderTransactionId}");
        }
        return string.Join(" · ", details);
    }
}
