using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class CheckoutPage : UserControl
{
    private readonly CheckoutViewModel _viewModel;
    private CheckoutModel _model => _viewModel.Model;

    public CheckoutPage(CheckoutViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _model.Dispose();
    }

    private async void OnBackClicked(object sender, RoutedEventArgs e)
    {
        await _model.BackToSalesAsync();
    }

    private async void OnSelectMethodClicked(object sender, RoutedEventArgs e)
    {
        // The chip lives in an ItemsControl template, so Tag can be transiently null while the
        // template is recycled; the item data context is the stable source of the tender option.
        var option = sender switch
        {
            FrameworkElement { Tag: CheckoutTenderOption tagged } => tagged,
            FrameworkElement { DataContext: CheckoutMethodChoice choice } => choice.Method,
            _ => (CheckoutTenderOption?)null
        };

        if (option is null)
        {
            return;
        }

        await _model.SelectMethodAsync(option.Value);
    }

    private async void OnKeypadClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string key })
            await _model.PressKeypadAsync(key);
    }

    private async void OnQuickAmountClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string amountText }
            && decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            await _model.SetTenderedAmountAsync(amount);
        }
    }

    private async void OnManualCardInputChanged(object sender, TextChangedEventArgs e)
    {
        await _model.SetManualCardInputsAsync(CardRefBox.Text ?? string.Empty, ManualCardCheckBox.IsChecked == true);
    }

    private async void OnManualCardCheckChanged(object sender, RoutedEventArgs e)
    {
        await _model.SetManualCardInputsAsync(CardRefBox.Text ?? string.Empty, ManualCardCheckBox.IsChecked == true);
    }

    private async void OnSplitInputChanged(object sender, TextChangedEventArgs e)
    {
        await _model.SetSplitInputsAsync(CashAllocBox.Text ?? string.Empty, SplitTenderedBox.Text ?? string.Empty);
    }

    private async void OnEditNoteClicked(object sender, RoutedEventArgs e)
    {
        var currentNote = await _model.OrderNote.Value() ?? string.Empty;
        var noteBox = new TextBox
        {
            Text = currentNote,
            PlaceholderText = "Ghi chú sẽ được lưu cùng đơn sau khi thanh toán (không bắt buộc)",
            AcceptsReturn = true,
            MinHeight = 84,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"]
        };

        var dialog = new ContentDialog
        {
            Title = "Ghi chú đơn",
            Content = noteBox,
            PrimaryButtonText = "Lưu ghi chú",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await _model.SetOrderNoteAsync(noteBox.Text ?? string.Empty);
    }
}
