using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class DiningManagementPage : UserControl
{
    private readonly DiningManagementViewModel _viewModel;
    private DiningManagementModel _model => _viewModel.Model;

    public DiningManagementPage(DiningManagementViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
        if (NewTableAreaCombo.SelectedItem is null && NewTableAreaCombo.Items.Count > 0)
            NewTableAreaCombo.SelectedIndex = 0;
    }

    private async void OnAddAreaClicked(object sender, RoutedEventArgs e)
    {
        await _model.AddAreaAsync(NewAreaNameBox.Text ?? string.Empty);
        if (string.IsNullOrEmpty(await _model.ErrorMessage.Value()))
            NewAreaNameBox.Text = string.Empty;
    }

    private async void OnEditAreaClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DiningAreaRow row }) return;
        var nameBox = new TextBox
        {
            Text = row.Name,
            Style = (Style)Application.Current.Resources["PosCompactInputStyle"]
        };
        var dialog = new ContentDialog
        {
            Title = "Đổi tên khu vực",
            Content = new PosField { Label = "Tên khu vực *", FieldContent = nameBox },
            PrimaryButtonText = "Lưu",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await _model.SaveAreaAsync(row.Id, nameBox.Text ?? string.Empty);
    }

    private async void OnArchiveAreaClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.ArchiveAreaAsync(id);
    }

    private async void OnRestoreAreaClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.RestoreAreaAsync(id);
    }

    private async void OnDeleteAreaClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DiningAreaRow row }) return;
        if (await ConfirmDeleteAsync("Xóa khu vực?", $"Khu vực \"{row.Name}\" sẽ bị xóa vĩnh viễn. Chỉ xóa được khi không còn bàn."))
            await _model.DeleteAreaAsync(row.Id);
    }

    private async void OnAddTableClicked(object sender, RoutedEventArgs e)
    {
        var areaId = (NewTableAreaCombo.SelectedItem as DiningChoiceItem)?.Id ?? string.Empty;
        await _model.AddTableAsync(areaId, NewTableNameBox.Text ?? string.Empty, NewTableSeatsBox.Text ?? "0");
        if (string.IsNullOrEmpty(await _model.ErrorMessage.Value()))
            NewTableNameBox.Text = string.Empty;
    }

    private async void OnEditTableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DiningTableRow row }) return;
        var areaChoices = await _model.AreaChoices.Value();

        var nameBox = new TextBox { Text = row.Name, Style = (Style)Application.Current.Resources["PosCompactInputStyle"] };
        var seatsBox = new TextBox { Text = row.Seats.ToString(CultureInfo.InvariantCulture), Style = (Style)Application.Current.Resources["PosCompactInputStyle"] };
        var areaCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = areaChoices,
            DisplayMemberPath = "Label",
            SelectedItem = areaChoices?.FirstOrDefault(a => a.Id == row.AreaId)
        };
        var statusCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        var statuses = new (DiningTableStatus Value, string Label)[]
        {
            (DiningTableStatus.Available, "Trống"),
            (DiningTableStatus.Occupied, "Đang phục vụ"),
            (DiningTableStatus.AwaitingPayment, "Chờ thanh toán"),
            (DiningTableStatus.NeedsCleaning, "Cần dọn"),
            (DiningTableStatus.Disabled, "Ngưng dùng")
        };
        foreach (var s in statuses)
            statusCombo.Items.Add(new ComboBoxItem { Content = s.Label, Tag = s.Value });
        statusCombo.SelectedIndex = Array.FindIndex(statuses, s => s.Value == row.Status);

        var panel = new StackPanel { Spacing = 10, MinWidth = 360 };
        panel.Children.Add(new PosField { Label = "Tên bàn *", FieldContent = nameBox });
        panel.Children.Add(new PosField { Label = "Khu vực", FieldContent = areaCombo });
        panel.Children.Add(new PosField { Label = "Số ghế", FieldContent = seatsBox });
        panel.Children.Add(new PosField { Label = "Trạng thái", FieldContent = statusCombo });

        var dialog = new ContentDialog
        {
            Title = $"Sửa bàn · {row.Name}",
            Content = panel,
            PrimaryButtonText = "Lưu thay đổi",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var areaId = (areaCombo.SelectedItem as DiningChoiceItem)?.Id ?? row.AreaId;
            var status = (statusCombo.SelectedItem as ComboBoxItem)?.Tag is DiningTableStatus st ? st : row.Status;
            await _model.SaveTableAsync(row.Id, areaId, nameBox.Text ?? string.Empty, seatsBox.Text ?? "0", status);
        }
    }

    private async void OnArchiveTableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.ArchiveTableAsync(id);
    }

    private async void OnRestoreTableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.RestoreTableAsync(id);
    }

    private async void OnDeleteTableClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: DiningTableRow row }) return;
        if (await ConfirmDeleteAsync("Xóa bàn?", $"Bàn \"{row.Name}\" sẽ bị xóa vĩnh viễn."))
            await _model.DeleteTableAsync(row.Id);
    }

    private async void OnTableSearchChanged(object sender, TextChangedEventArgs e)
        => await _model.SetTableSearchAsync(TableSearchBox.Text ?? string.Empty);

    private async void OnTableAreaFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TableAreaFilterCombo.SelectedItem is DiningChoiceItem item)
            await _model.SetAreaFilterAsync(item.Id);
    }

    private async void OnTableStatusFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (TableStatusFilterCombo.SelectedItem is ComboBoxItem { Tag: string status })
            await _model.SetStatusFilterAsync(status);
    }

    private async Task<bool> ConfirmDeleteAsync(string title, string message)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = "Xóa vĩnh viễn",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
