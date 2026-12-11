using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Pos.Uno.Presentation;

public sealed partial class WaiterDevicesPage : UserControl
{
    private readonly WaiterDevicesViewModel _viewModel;
    private WaiterDevicesModel _model => _viewModel.Model;

    public WaiterDevicesPage(WaiterDevicesViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private async void OnCopyPairUrlClicked(object sender, RoutedEventArgs e)
    {
        var url = await _model.IssuedPairUrl ?? string.Empty;
        var code = await _model.IssuedPairCode ?? string.Empty;
        var text = string.IsNullOrWhiteSpace(url) ? code : url;
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(text);
            Clipboard.SetContent(pkg);
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => "Đã sao chép thông tin ghép nối thiết bị.");
        }
        catch
        {
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => $"Mã ghép nối: {text}");
        }
    }

    private async void OnRevokeDeviceClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: WaiterDeviceRow row })
            await _model.RevokeDeviceAsync(row);
    }
}
