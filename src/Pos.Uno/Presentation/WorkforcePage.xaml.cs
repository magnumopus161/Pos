using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class WorkforcePage : UserControl
{
    private readonly WorkforceViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private WorkforceModel _model => _viewModel.Model;
    private bool _suppress;

    public WorkforcePage(WorkforceViewModel viewModel, IPosAppEnvironment environment)
    {
        _viewModel = viewModel;
        _environment = environment;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try { await _model.InitializeAsync(); }
        finally { _suppress = false; }
    }

    private async void OnExportCsvClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var (fileName, content) = await _model.BuildCsvExportAsync();
            var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, content);
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => $"Đã xuất CSV nhân sự: {path}");
        }
        catch (Exception ex)
        {
            await _model.FeedbackIsError.SetAsync(true);
            await _model.FeedbackMessage.UpdateAsync(_ => ex.Message);
        }
    }

    private async void OnBeginCorrectClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WorkforceAttendanceRow row })
            await _model.BeginCorrectionAsync(row);
    }

    private async void OnScheduleUserChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (ScheduleUserCombo.SelectedItem is WorkforceChoiceItem item)
            await _model.ScheduleUserInput.UpdateAsync(_ => item.Id);
    }

    private async void OnSwapFirstChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (SwapFirstCombo.SelectedItem is WorkforceChoiceItem item)
            await _model.SwapFirstInput.UpdateAsync(_ => item.Id);
    }

    private async void OnSwapSecondChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (SwapSecondCombo.SelectedItem is WorkforceChoiceItem item)
            await _model.SwapSecondInput.UpdateAsync(_ => item.Id);
    }
}
