using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;

namespace Pos.Uno.Presentation;

public sealed partial class DataOnboardingPage : UserControl
{
    private readonly DataOnboardingViewModel _viewModel;
    private readonly IPosAppEnvironment _environment;
    private DataOnboardingModel _model => _viewModel.Model;
    private bool _suppress;

    public DataOnboardingPage(DataOnboardingViewModel viewModel, IPosAppEnvironment environment)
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
        try
        {
            await _model.InitializeAsync();
            var section = await _model.SelectedSection;
            ApplyActiveTab(section);
        }
        finally
        {
            _suppress = false;
        }
    }

    private async void OnSectionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text } && int.TryParse(text, out var section))
        {
            ApplyActiveTab(section);
            await _model.SelectSectionAsync(section);
        }
    }

    private void ApplyActiveTab(int section)
    {
        var active = (Style)Application.Current.Resources["PosTabActiveButtonStyle"];
        var outline = (Style)Application.Current.Resources["PosTabInactiveButtonStyle"];

        TabWizardBtn.Style = section == DataOnboardingModel.SectionWizard ? active : outline;
        TabImportBtn.Style = section == DataOnboardingModel.SectionImport ? active : outline;
        TabChecklistBtn.Style = section == DataOnboardingModel.SectionChecklist ? active : outline;
        TabHistoryBtn.Style = section == DataOnboardingModel.SectionHistory ? active : outline;

        SectionWizardPanel.Visibility = section == DataOnboardingModel.SectionWizard ? Visibility.Visible : Visibility.Collapsed;
        SectionImportPanel.Visibility = section == DataOnboardingModel.SectionImport ? Visibility.Visible : Visibility.Collapsed;
        SectionChecklistPanel.Visibility = section == DataOnboardingModel.SectionChecklist ? Visibility.Visible : Visibility.Collapsed;
        SectionHistoryPanel.Visibility = section == DataOnboardingModel.SectionHistory ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnWizardActionClicked(object sender, RoutedEventArgs e)
    {
        await _model.OpenStepActionAsync();
        ApplyActiveTab(await _model.SelectedSection);
    }

    private async void OnModuleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (ModuleCombo.SelectedItem is ComboBoxItem { Tag: string module })
        {
            await _model.ModuleInput.UpdateAsync(_ => module);
            await _model.ResetPreviewAsync();
        }
    }

    private async void OnPolicyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (PolicyCombo.SelectedItem is ComboBoxItem { Tag: string policy })
            await _model.PolicyInput.UpdateAsync(_ => policy);
    }

    private async void OnDownloadTemplateClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var (fileName, content) = await _model.BuildTemplateExportAsync();
            var path = await PosExportHelper.SaveCsvAsync(_environment, fileName, content);
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => $"Đã xuất file CSV mẫu: {path}");
        }
        catch (Exception ex)
        {
            await _model.FeedbackIsError.SetAsync(true);
            await _model.FeedbackMessage.UpdateAsync(_ => ex.Message);
        }
    }

    private async void OnOpenCheckPathClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OnboardingCheckRow row })
            await _model.OpenCheckPathAsync(row);
    }

    private async void OnRollbackBatchClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OnboardingBatchRow row })
            await _model.RollbackBatchAsync(row);
    }
}
