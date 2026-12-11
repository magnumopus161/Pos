using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class CloseShiftPage : UserControl
{
    private readonly CloseShiftViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private CloseShiftModel _model => _viewModel.Model;

    public CloseShiftPage(CloseShiftViewModel viewModel, IPosAppEnvironment environment)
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
    }

    private async void OnActualCashChanged(object sender, TextChangedEventArgs e)
    {
        await _model.UpdateActualCashTextAsync(ActualCashBox.Text ?? string.Empty);
    }

    private async void OnNoteChanged(object sender, TextChangedEventArgs e)
    {
        await _model.UpdateNoteAsync(NoteBox.Text ?? string.Empty);
    }

    private async void OnExportDraftClicked(object sender, RoutedEventArgs e)
    {
        var csv = _model.BuildDraftCsvContent();
        if (string.IsNullOrWhiteSpace(csv)) return;
        var fileName = $"ket-ca-nhap-{DateTime.Now:yyyy-MM-dd-HHmmss}.csv";
        var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, csv);
        ExportAlert.Message = $"Đã xuất nháp kết ca: {path}";
    }
}
