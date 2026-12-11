using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace Pos.Uno.Presentation;

public sealed partial class SelfOrdersPage : UserControl
{
    private readonly SelfOrdersViewModel _viewModel;
    private SelfOrdersModel _model => _viewModel.Model;

    public SelfOrdersPage(SelfOrdersViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private void OnUnloaded(object sender, RoutedEventArgs e)
        => _model.Dispose();

    private async void OnCopyIssuedUrlClicked(object sender, RoutedEventArgs e)
    {
        var url = await _model.IssuedUrl ?? string.Empty;
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(url);
            Clipboard.SetContent(pkg);
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => "Đã sao chép đường dẫn QR vào bộ nhớ tạm.");
        }
        catch
        {
            await _model.FeedbackIsError.SetAsync(false);
            await _model.FeedbackMessage.UpdateAsync(_ => $"URL QR: {url}");
        }
    }

    private async void OnRevokeSessionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SelfOrderSessionRow row })
            await _model.RevokeSessionAsync(row);
    }

    private async void OnAcceptRequestClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SelfOrderRequestRow row })
            await _model.AcceptRequestAsync(row);
    }

    private async void OnBeginRejectClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SelfOrderRequestRow row })
            await _model.BeginRejectAsync(row);
    }

    private async void OnOpenBillsClicked(object sender, RoutedEventArgs e)
        => await _model.OpenBillsAsync();
}
