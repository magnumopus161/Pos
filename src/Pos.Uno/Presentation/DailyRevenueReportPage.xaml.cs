using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class DailyRevenueReportPage : UserControl
{
    private readonly DailyRevenueReportViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private DailyRevenueReportModel _model => _viewModel.Model;

    public DailyRevenueReportPage(DailyRevenueReportViewModel viewModel, IPosAppEnvironment environment)
    {
        _viewModel = viewModel;
        _environment = environment;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
        StartDatePicker.MaxDate = DateTimeOffset.Now;
        EndDatePicker.MaxDate = DateTimeOffset.Now;
        StartDatePicker.Date = await _model.StartDate.Value();
        EndDatePicker.Date = await _model.EndDate.Value();
    }

    private async void OnApplyDateRangeClicked(object sender, RoutedEventArgs e)
    {
        var start = StartDatePicker.Date ?? DateTimeOffset.Now;
        var end = EndDatePicker.Date ?? start;
        await _model.SetDateRangeAsync(start, UseEndDateCheck.IsChecked == true, end);
    }

    private async void OnShiftFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ShiftCombo.SelectedItem is ComboBoxItem { Tag: string value })
            await _model.SetShiftFilterAsync(value);
    }

    private async void OnCashierFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CashierCombo.SelectedItem is ReportChoiceItem choice)
            await _model.SetCashierFilterAsync(choice.Value);
    }

    private async void OnExportCsvClicked(object sender, RoutedEventArgs e)
    {
        var csv = _model.BuildCsvContent();
        if (string.IsNullOrWhiteSpace(csv)) return;
        var date = await _model.StartDate.Value();
        var fileName = $"bao-cao-doanh-thu-{date:yyyy-MM-dd}.csv";
        var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, csv);
        ExportAlert.Message = $"Đã xuất báo cáo doanh thu: {path}";
    }
}
