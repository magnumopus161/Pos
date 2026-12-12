using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class SettingsPage : UserControl
{
    private readonly SettingsViewModel _viewModel;
    private SettingsModel _model => _viewModel.Model;
    private bool _suppress;
    private int _activeSection;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _pairingTimer;

    public SettingsPage(SettingsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try { await _model.InitializeAsync(); }
        finally { _suppress = false; }
        // Keep whatever tab the operator already chose while settings were still loading.
        ApplyActiveTab(_activeSection);
        await SyncAllComboSelectionsAsync();
        await _model.RefreshClientPairingAsync();
        StartPairingPoll();
    }

    /// <summary>
    /// A joining Client waits only a short while, so the Server prompt is polled while this page is open.
    /// Approval itself stays an explicit operator action.
    /// </summary>
    private void StartPairingPoll()
    {
        if (_pairingTimer is not null)
        {
            return;
        }

        _pairingTimer = DispatcherQueue.CreateTimer();
        _pairingTimer.Interval = TimeSpan.FromSeconds(2);
        _pairingTimer.IsRepeating = true;
        _pairingTimer.Tick += async (_, _) =>
        {
            try
            {
                await _model.RefreshClientPairingAsync();
            }
            catch
            {
                // The pairing surface is best-effort; a failed poll must never break settings.
            }
        };
        _pairingTimer.Start();
    }

    private void OnLanPairingToggled(object sender, RoutedEventArgs e)
    {
        if (_suppress || sender is not ToggleSwitch toggle)
        {
            return;
        }

        var enabled = toggle.IsOn;
        _ = DispatcherQueue.TryEnqueue(async () => await _model.SetLanPairingEnabledAsync(enabled));
    }

    private async void OnSectionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text } && int.TryParse(text, out var section))
        {
            _activeSection = section;
            ApplyActiveTab(section);
            await _model.SelectSectionAsync(section);
        }
    }

    private void ApplyActiveTab(int section)
    {
        var active = (Style)Application.Current.Resources["PosTabActiveButtonStyle"];
        var outline = (Style)Application.Current.Resources["PosTabInactiveButtonStyle"];

        TabGeneralBtn.Style = section == 0 ? active : outline;
        TabPaymentBtn.Style = section == 1 ? active : outline;
        TabPrintBtn.Style = section == 2 ? active : outline;
        TabShiftsBtn.Style = section == 3 ? active : outline;
        TabFeaturesBtn.Style = section == 4 ? active : outline;

        SectionGeneralPanel.Visibility = section == 0 ? Visibility.Visible : Visibility.Collapsed;
        SectionPaymentPanel.Visibility = section == 1 ? Visibility.Visible : Visibility.Collapsed;
        SectionPrintPanel.Visibility = section == 2 ? Visibility.Visible : Visibility.Collapsed;
        SectionShiftsPanel.Visibility = section == 3 ? Visibility.Visible : Visibility.Collapsed;
        SectionFeaturesPanel.Visibility = section == 4 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnVatPercentTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppress) return;
        await _model.UpdateVatExampleAsync();
    }

    private async void OnVatModeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        await _model.UpdateVatModeAsync(VatModeCombo.SelectedIndex);
    }

    private async void OnEdcModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (EdcModeCombo.SelectedItem is ComboBoxItem { Tag: string mode })
            await _model.EdcModeInput.UpdateAsync(_ => mode);
    }

    private async void OnPayOsApiKeyChanged(object sender, RoutedEventArgs e)
        => await _model.PayOsApiKeyInput.UpdateAsync(_ => PayOsApiKeyBox.Password);

    private async void OnPayOsChecksumChanged(object sender, RoutedEventArgs e)
        => await _model.PayOsChecksumKeyInput.UpdateAsync(_ => PayOsChecksumBox.Password);

    private async void OnPaymentAdminPassChanged(object sender, RoutedEventArgs e)
        => await _model.PaymentAdminPasswordInput.UpdateAsync(_ => PaymentAdminPassBox.Password);

    /// <summary>
    /// Shows the saved ComboBox selections. Without this the combos always display index 0, so the next save
    /// could silently revert a configured adapter/provider/mode.
    /// </summary>
    private async Task SyncAllComboSelectionsAsync()
    {
        SyncComboSelection(PaperWidthCombo, await _model.PaperWidth);
        SyncComboSelection(ReceiptAdapterCombo, await _model.ReceiptAdapter);
        SyncComboSelection(LabelTransportCombo, await _model.LabelTransport);
        SyncComboSelection(InvoiceModeCombo, await _model.InvoiceMode);
        SyncComboSelection(InvoiceProviderCombo, await _model.InvoiceProvider);
        SyncComboSelection(EdcModeCombo, await _model.EdcModeInput);
    }

    private void SyncComboSelection(ComboBox combo, string? saved)
    {
        if (string.IsNullOrWhiteSpace(saved))
        {
            return;
        }

        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem { Tag: string tag } && string.Equals(tag, saved, StringComparison.Ordinal))
            {
                _suppress = true;
                try { combo.SelectedItem = item; }
                finally { _suppress = false; }
                return;
            }
        }
    }

    private async Task SyncPrintCombosToModelAsync()
    {
        if (PaperWidthCombo.SelectedItem is ComboBoxItem { Tag: string paper })
            await _model.PaperWidth.UpdateAsync(_ => paper);
        if (ReceiptAdapterCombo.SelectedItem is ComboBoxItem { Tag: string adapter })
            await _model.ReceiptAdapter.UpdateAsync(_ => adapter);
        if (LabelTransportCombo.SelectedItem is ComboBoxItem { Tag: string transport })
            await _model.LabelTransport.UpdateAsync(_ => transport);
        if (InvoiceModeCombo.SelectedItem is ComboBoxItem { Tag: string mode })
            await _model.InvoiceMode.UpdateAsync(_ => mode);
        if (InvoiceProviderCombo.SelectedItem is ComboBoxItem { Tag: string provider })
            await _model.InvoiceProvider.UpdateAsync(_ => provider);
    }

    /// <summary>
    /// The ComboBox selection is the operator's actual choice; push it into the model before saving or
    /// test-printing so a UIA selection that did not raise SelectionChanged can never persist the stale adapter.
    /// </summary>
    private async void OnSaveReceiptSettingsClicked(object sender, RoutedEventArgs e)
    {
        await SyncPrintCombosToModelAsync();
        await _model.SaveReceiptInvoiceSettingsAsync();
    }

    private async void OnTestPrintClicked(object sender, RoutedEventArgs e)
    {
        await SyncPrintCombosToModelAsync();
        await _model.TestPrintAsync();
    }

    private async void OnApplySuggestedPrinterClicked(object sender, RoutedEventArgs e)
    {
        await _model.ApplySuggestedPrinterAsync();
        await SyncAllComboSelectionsAsync();
    }

    private async void OnPaperWidthChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (PaperWidthCombo.SelectedItem is ComboBoxItem { Tag: string width })
            await _model.PaperWidth.UpdateAsync(_ => width);
    }

    private async void OnReceiptAdapterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (ReceiptAdapterCombo.SelectedItem is ComboBoxItem { Tag: string adapter })
            await _model.ReceiptAdapter.UpdateAsync(_ => adapter);
    }

    private async void OnLabelTransportChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (LabelTransportCombo.SelectedItem is ComboBoxItem { Tag: string transport })
            await _model.LabelTransport.UpdateAsync(_ => transport);
    }

    private async void OnInvoiceModeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (InvoiceModeCombo.SelectedItem is ComboBoxItem { Tag: string mode })
            await _model.InvoiceMode.UpdateAsync(_ => mode);
    }

    private async void OnInvoiceProviderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (InvoiceProviderCombo.SelectedItem is ComboBoxItem { Tag: string provider })
            await _model.InvoiceProvider.UpdateAsync(_ => provider);
    }

    private async void OnInvoiceClientIdChanged(object sender, RoutedEventArgs e)
        => await _model.InvoiceClientIdInput.UpdateAsync(_ => InvoiceClientIdBox.Password);

    private async void OnInvoiceClientSecretChanged(object sender, RoutedEventArgs e)
        => await _model.InvoiceClientSecretInput.UpdateAsync(_ => InvoiceClientSecretBox.Password);

    private async void OnLoyaltyBasisChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (LoyaltyBasisCombo.SelectedItem is ComboBoxItem { Tag: string basis })
            await _model.LoyaltyEarnBasisInput.UpdateAsync(_ => basis);
    }

    private async void OnMoveShiftUpClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SettingsShiftRow row })
            await _model.MoveShiftUpAsync(row);
    }

    private async void OnMoveShiftDownClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SettingsShiftRow row })
            await _model.MoveShiftDownAsync(row);
    }

    private async void OnEditShiftClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SettingsShiftRow row })
            await _model.EditShiftAsync(row);
    }

    private async void OnRemoveShiftClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SettingsShiftRow row })
            await _model.RemoveShiftAsync(row);
    }
}
