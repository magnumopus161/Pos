using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class TransactionHistoryPage : UserControl
{
    private readonly TransactionHistoryViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private readonly IServiceProvider _services;
    private TransactionHistoryModel _model => _viewModel.Model;
    private bool _suppressDateEvent;

    public TransactionHistoryPage(
        TransactionHistoryViewModel viewModel,
        IPosAppEnvironment environment,
        IServiceProvider services)
    {
        _viewModel = viewModel;
        _environment = environment;
        _services = services;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
        await SyncDatePickerAsync();
    }

    private async Task SyncDatePickerAsync()
    {
        _suppressDateEvent = true;
        try
        {
            var selected = await _model.SelectedDate.Value();
            DatePicker.MaxDate = DateTimeOffset.Now;
            DatePicker.Date = selected;
        }
        finally
        {
            _suppressDateEvent = false;
        }
    }

    private async void OnDatePickerChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (_suppressDateEvent || !args.NewDate.HasValue) return;
        await _model.SelectDateAsync(args.NewDate.Value);
    }

    private async void OnPreviousDayClicked(object sender, RoutedEventArgs e)
    {
        await _model.PreviousDayAsync();
        await SyncDatePickerAsync();
    }

    private async void OnNextDayClicked(object sender, RoutedEventArgs e)
    {
        await _model.NextDayAsync();
        await SyncDatePickerAsync();
    }

    private async void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        await _model.SetSearchQueryAsync(SearchBox.Text ?? string.Empty);
    }

    private async void OnStatusFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StatusCombo.SelectedItem is ComboBoxItem { Tag: string value })
            await _model.SetStatusFilterAsync(value);
    }

    private async void OnShiftFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ShiftCombo.SelectedItem is ComboBoxItem { Tag: string value })
            await _model.SetShiftFilterAsync(value);
    }

    private async void OnCashierFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CashierCombo.SelectedItem is HistoryChoiceItem choice)
            await _model.SetCashierFilterAsync(choice.Value);
    }

    private async void OnOpenDetailClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Order order })
            await OrderDetailDialog.ShowAsync(XamlRoot, order, _services);
    }

    private async void OnExportOrdersClicked(object sender, RoutedEventArgs e)
    {
        var selectedDate = await _model.SelectedDate.Value();
        var fileName = $"giao-dich-{selectedDate:yyyy-MM-dd}.csv";
        var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, _model.BuildOrdersCsvContent());
        ExportAlert.Message = $"Đã xuất báo cáo giao dịch: {path}";
    }

    private async void OnInspectShiftReportClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: HistoryShiftReportRow row }) return;

        var content = new StackPanel { Spacing = 8, MinWidth = 420 };
        content.Children.Add(new TextBlock
        {
            Text = $"{row.CashierName} · {row.BusinessDateText} · đóng lúc {row.ClosedAtText}",
            FontSize = 12,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["MutedForegroundBrush"]
        });
        content.Children.Add(new TextBlock { Text = $"Doanh thu: {row.NetRevenueFormatted} · HT: {row.SystemCashFormatted} · TT: {row.ActualCashFormatted} ({row.CashDifferenceLabel})", FontSize = 13 });
        content.Children.Add(new TextBlock { Text = $"Tiền mặt: {row.PaymentCashFormatted} · QR: {row.PaymentQrFormatted} · Thẻ: {row.PaymentCardFormatted} · Khác: {row.PaymentOtherFormatted}", FontSize = 12 });
        if (!string.IsNullOrWhiteSpace(row.Note))
            content.Children.Add(new Controls.PosAlert { Severity = Controls.PosAlertSeverity.Warning, Message = row.Note });

        var dialog = new ContentDialog
        {
            Title = $"Báo cáo {row.ShiftDisplayName}",
            Content = content,
            PrimaryButtonText = "Xuất CSV",
            CloseButtonText = "Đóng",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var csv = TransactionHistoryModel.BuildShiftReportCsvContent(row.Report);
            var fileName = $"bao-cao-ca-{row.Report.BusinessDate:yyyy-MM-dd}-{row.Report.Id}.csv";
            var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, csv);
            ExportAlert.Message = $"Đã xuất báo cáo ca: {path}";
        }
    }
}
