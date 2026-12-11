using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class CashLedgerPage : UserControl
{
    private readonly CashLedgerViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private readonly IPosSession _auth;
    private CashLedgerModel _model => _viewModel.Model;

    public CashLedgerPage(
        CashLedgerViewModel viewModel,
        IPosAppEnvironment environment,
        IPosSession auth)
    {
        _viewModel = viewModel;
        _environment = environment;
        _auth = auth;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
        FromDatePicker.MaxDate = DateTimeOffset.Now;
        ThroughDatePicker.MaxDate = DateTimeOffset.Now;
        FromDatePicker.Date = await _model.FromDate.Value();
        ThroughDatePicker.Date = await _model.ThroughDate.Value();
    }

    private async void OnFilterRangeClicked(object sender, RoutedEventArgs e)
    {
        var from = FromDatePicker.Date ?? DateTimeOffset.Now;
        var through = ThroughDatePicker.Date ?? from;
        if (through < from)
        {
            through = from;
            ThroughDatePicker.Date = through;
        }
        await _model.SetDateRangeAsync(from, through);
    }

    private async void OnExportCsvClicked(object sender, RoutedEventArgs e)
    {
        var fileName = $"so-quy-{DateTime.Now:yyyy-MM-dd}.csv";
        var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, _model.BuildCsvContent());
        ExportAlert.Message = $"Đã xuất sổ quỹ: {path}";
    }

    private async void OnAddMovementClicked(object sender, RoutedEventArgs e)
    {
        await _model.ResetMovementDraftAsync();
        var isPaidIn = true;

        var paidInBtn = new Button
        {
            Content = "Thu vào",
            Style = (Style)Application.Current.Resources["PosPrimaryButtonStyle"]
        };
        var paidOutBtn = new Button
        {
            Content = "Chi ra",
            Style = (Style)Application.Current.Resources["PosOutlineButtonStyle"]
        };

        void SyncTypeButtons()
        {
            paidInBtn.Style = (Style)Application.Current.Resources[isPaidIn ? "PosPrimaryButtonStyle" : "PosOutlineButtonStyle"];
            paidOutBtn.Style = (Style)Application.Current.Resources[!isPaidIn ? "PosPrimaryButtonStyle" : "PosOutlineButtonStyle"];
        }

        paidInBtn.Click += async (_, _) =>
        {
            isPaidIn = true;
            SyncTypeButtons();
            await _model.SetMovementTypePaidInAsync(true);
        };
        paidOutBtn.Click += async (_, _) =>
        {
            isPaidIn = false;
            SyncTypeButtons();
            await _model.SetMovementTypePaidInAsync(false);
        };

        var amountBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Số tiền (VND)"
        };
        var categoryBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Ví dụ: Bổ sung tiền lẻ"
        };
        var reasonBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Lý do thu/chi",
            AcceptsReturn = true,
            MinHeight = 64,
            TextWrapping = TextWrapping.Wrap
        };
        var managerUserBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Tài khoản quản lý"
        };
        var managerPasswordBox = new PasswordBox
        {
            Style = (Style)Application.Current.Resources["PosCompactPasswordStyle"],
            PlaceholderText = "Mật khẩu quản lý"
        };

        var approvalPanel = new StackPanel
        {
            Spacing = 8,
            Visibility = Visibility.Collapsed
        };
        approvalPanel.Children.Add(new PosField { Label = "Tài khoản quản lý duyệt", FieldContent = managerUserBox });
        approvalPanel.Children.Add(new PosField { Label = "Mật khẩu quản lý", FieldContent = managerPasswordBox });

        void RefreshApprovalVisibility()
        {
            var amount = decimal.TryParse(amountBox.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
            var needs = amount >= CashLedgerService.ManagerApprovalThreshold && !_auth.HasPermission(PosPermission.CashLedgerReverse);
            approvalPanel.Visibility = needs ? Visibility.Visible : Visibility.Collapsed;
        }

        amountBox.TextChanged += (_, _) => RefreshApprovalVisibility();

        var editorErrorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };

        var content = new StackPanel { Spacing = 10, MinWidth = 400 };
        content.Children.Add(new PosField
        {
            Label = "Loại movement",
            FieldContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { paidInBtn, paidOutBtn }
            }
        });
        content.Children.Add(new PosField { Label = "Số tiền (VND)", FieldContent = amountBox });
        content.Children.Add(new PosField { Label = "Loại thu/chi", FieldContent = categoryBox });
        content.Children.Add(new PosField { Label = "Lý do", FieldContent = reasonBox });
        content.Children.Add(approvalPanel);
        content.Children.Add(editorErrorAlert);

        var dialog = new ContentDialog
        {
            Title = "Ghi nhận thu / chi",
            Content = content,
            PrimaryButtonText = "Ghi sổ",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                await _model.UpdateMovementDraftAsync(
                    amountBox.Text ?? string.Empty,
                    categoryBox.Text ?? string.Empty,
                    reasonBox.Text ?? string.Empty,
                    managerUserBox.Text ?? string.Empty,
                    managerPasswordBox.Password ?? string.Empty);
                await _model.SaveMovementAsync();
                var err = await _model.EditorError.Value();
                if (!string.IsNullOrWhiteSpace(err))
                {
                    editorErrorAlert.Message = err;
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

    private async void OnReverseMovementClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string movementId }) return;
        await _model.BeginReverseAsync(movementId);
        var summary = await _model.ReversingSummary.Value();

        var reasonBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Nhập lý do đảo bút toán",
            AcceptsReturn = true,
            MinHeight = 68,
            TextWrapping = TextWrapping.Wrap
        };
        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };

        var content = new StackPanel { Spacing = 10, MinWidth = 380 };
        content.Children.Add(new TextBlock
        {
            Text = $"Bút toán gốc không bị sửa hoặc xóa. ({summary})",
            FontSize = 12,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["MutedForegroundBrush"],
            TextWrapping = TextWrapping.Wrap
        });
        content.Children.Add(new PosField { Label = "Lý do đảo", FieldContent = reasonBox });
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = "Đảo bút toán",
            Content = content,
            PrimaryButtonText = "Xác nhận đảo",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                await _model.UpdateReversalReasonAsync(reasonBox.Text ?? string.Empty);
                await _model.ReverseAsync();
                var err = await _model.ReversalError.Value();
                if (!string.IsNullOrWhiteSpace(err))
                {
                    errorAlert.Message = err;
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
}
