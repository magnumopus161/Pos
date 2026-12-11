using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class HardwareSupportPage : UserControl
{
    private readonly HardwareSupportViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private HardwareSupportModel _model => _viewModel.Model;

    public HardwareSupportPage(HardwareSupportViewModel viewModel, IPosAppEnvironment environment)
    {
        _viewModel = viewModel;
        _environment = environment;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private async void OnExportBundleClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var bundle = await _model.ExportDiagnosticsBundleAsync();
            var exportsDir = Path.Combine(_environment.AppDataDirectory, "exports");
            Directory.CreateDirectory(exportsDir);
            var fullPath = Path.Combine(exportsDir, bundle.FileName);
            await File.WriteAllBytesAsync(fullPath, bundle.Content);
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => $"Đã xuất gói chẩn đoán: {fullPath}");
        }
        catch (Exception ex)
        {
            await _model.FeedbackIsError.SetAsync(true);
            await _model.FeedbackMessage.UpdateAsync(_ => ex.Message);
        }
    }
}
