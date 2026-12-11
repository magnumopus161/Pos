using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class KitchenPage : UserControl
{
    private readonly KitchenViewModel _viewModel;
    private KitchenModel _model => _viewModel.Model;

    public KitchenPage(KitchenViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
        if (StationFilterCombo.SelectedItem is null && StationFilterCombo.Items.Count > 0)
            StationFilterCombo.SelectedIndex = 0;
    }

    private async void OnStationFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (StationFilterCombo.SelectedItem is KitchenStationChoice choice)
            await _model.SelectStationAsync(choice.Id);
    }

    private async void OnAdvanceLineClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: KitchenTicketLineRow line })
            await _model.AdvanceLineAsync(line.TicketId, line.LineId, line.NextStatus);
    }

    private async void OnResendTicketClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string ticketId })
            await _model.ResendTicketAsync(ticketId);
    }

    private async void OnManageStationsClicked(object sender, RoutedEventArgs e)
    {
        var stations = await _model.Stations.Value();
        var listText = stations is null || stations.Count == 0
            ? "Chưa có quầy nào."
            : string.Join("\n", stations.Select(s =>
                $"- {s.Name} {(s.IsDefault ? "(Mặc định)" : "")}: {string.Join(", ", s.CategoryNames)}"));

        var nameBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Ví dụ: Quầy Pha Chế"
        };
        var catsBox = new TextBox
        {
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"],
            PlaceholderText = "Danh mục phân cách dấu phẩy (vd: Cà phê, Trà)"
        };
        var defaultBox = new CheckBox { Content = "Đặt làm quầy mặc định" };

        var panel = new StackPanel { Spacing = 10, MinWidth = 400 };
        panel.Children.Add(new TextBlock { Text = listText, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new Border { Height = 1, Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["BorderBrush"] });
        panel.Children.Add(new PosField { Label = "Thêm quầy mới *", FieldContent = nameBox });
        panel.Children.Add(new PosField { Label = "Nhóm danh mục", FieldContent = catsBox });
        panel.Children.Add(defaultBox);

        var dialog = new ContentDialog
        {
            Title = "Quản lý quầy bar / bếp",
            Content = panel,
            PrimaryButtonText = "Lưu quầy",
            CloseButtonText = "Đóng",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await _model.SaveStationAsync(string.Empty, nameBox.Text ?? string.Empty, catsBox.Text ?? string.Empty, defaultBox.IsChecked == true);
    }
}
