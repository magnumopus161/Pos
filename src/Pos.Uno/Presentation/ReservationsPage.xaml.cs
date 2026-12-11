using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class ReservationsPage : UserControl
{
    private readonly ReservationsViewModel _viewModel;
    private ReservationsModel _model => _viewModel.Model;
    private bool _suppressDateEvent;

    public ReservationsPage(ReservationsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await _model.InitializeAsync();
        await SyncDatePickerAsync();
    }

    private async Task SyncDatePickerAsync()
    {
        _suppressDateEvent = true;
        try { DatePicker.Date = await _model.SelectedDate.Value(); }
        finally { _suppressDateEvent = false; }
    }

    private async void OnDatePickerChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (_suppressDateEvent || !args.NewDate.HasValue) return;
        await _model.SelectDateAsync(args.NewDate.Value);
    }

    private async void OnPrevDateClicked(object sender, RoutedEventArgs e)
    {
        await _model.ShiftDateAsync(-1);
        await SyncDatePickerAsync();
    }

    private async void OnNextDateClicked(object sender, RoutedEventArgs e)
    {
        await _model.ShiftDateAsync(1);
        await SyncDatePickerAsync();
    }

    private async void OnSearchChanged(object sender, TextChangedEventArgs e)
        => await _model.SetSearchQueryAsync(SearchBox.Text ?? string.Empty);

    private async void OnAddBookingClicked(object sender, RoutedEventArgs e)
        => await ShowEditorDialogAsync(null, ReservationKind.Booking);

    private async void OnAddWaitlistClicked(object sender, RoutedEventArgs e)
        => await ShowEditorDialogAsync(null, ReservationKind.Waitlist);

    private async void OnEditClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ReservationRowItem row }) return;
        var full = await _model.FindByIdAsync(row.Id);
        if (full is not null)
            await ShowEditorDialogAsync(full, full.Kind);
    }

    private async Task ShowEditorDialogAsync(Reservation? editing, ReservationKind defaultKind)
    {
        var currentSelectedDate = await _model.SelectedDate.Value();
        var initialDate = editing is null ? DateOnly.FromDateTime(currentSelectedDate.Date) : DateOnly.FromDateTime(editing.StartsAt.LocalDateTime);
        var kind = editing?.Kind ?? defaultKind;

        var areas = _model.GetAreas();
        var tables = _model.GetTables();

        var nameBox = CreateInput(editing?.CustomerName ?? string.Empty, "Tên khách hàng *");
        var phoneBox = CreateInput(editing?.Phone ?? string.Empty, "Số điện thoại *");
        var partyBox = CreateInput((editing?.PartySize ?? 2).ToString(CultureInfo.InvariantCulture), "2");
        var editorDatePicker = new CalendarDatePicker
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Date = new DateTimeOffset(initialDate.ToDateTime(TimeOnly.MinValue))
        };
        var startBox = CreateInput(editing?.StartsAt.LocalDateTime.ToString("HH:mm") ?? DateTime.Now.ToString("HH:mm"), "HH:mm");
        var endBox = CreateInput(editing?.EndsAt.LocalDateTime.ToString("HH:mm") ?? DateTime.Now.AddHours(2).ToString("HH:mm"), "HH:mm");
        var noteBox = CreateInput(editing?.Note ?? string.Empty, "Ghi chú thêm (không bắt buộc)");

        var areaCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        areaCombo.Items.Add(new ComboBoxItem { Content = "Không chọn khu vực", Tag = string.Empty });
        foreach (var a in areas) areaCombo.Items.Add(new ComboBoxItem { Content = a.Name, Tag = a.Id });
        areaCombo.SelectedIndex = editing?.AreaId is { } aid ? Math.Max(0, areas.ToList().FindIndex(a => a.Id == aid) + 1) : 0;

        var tableCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        tableCombo.Items.Add(new ComboBoxItem { Content = "Chưa gán bàn", Tag = string.Empty });
        foreach (var t in tables.Where(x => !x.IsArchived)) tableCombo.Items.Add(new ComboBoxItem { Content = t.Name, Tag = t.Id });
        tableCombo.SelectedIndex = 0;
        if (editing?.TableId is { } tid)
        {
            for (var i = 1; i < tableCombo.Items.Count; i++)
                if (tableCombo.Items[i] is ComboBoxItem { Tag: string id } && id == tid) { tableCombo.SelectedIndex = i; break; }
        }

        var overrideBox = new CheckBox { Content = "Ghi đè xung đột bàn/giờ nếu trùng" };
        var overrideReasonBox = CreateInput(string.Empty, "Lý do ghi đè xung đột");
        var overridePanel = new StackPanel { Spacing = 6, Visibility = Visibility.Collapsed };
        overridePanel.Children.Add(overrideBox);
        overridePanel.Children.Add(overrideReasonBox);

        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var panel = new StackPanel { Spacing = 10, MinWidth = 420 };
        var contactGrid = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        contactGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        contactGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        contactGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contactGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        contactGrid.Children.Add(new PosField { Label = "Tên khách *", FieldContent = nameBox });
        var phoneField = new PosField { Label = "Số điện thoại *", FieldContent = phoneBox };
        Grid.SetColumn(phoneField, 1);
        contactGrid.Children.Add(phoneField);
        var partyField = new PosField { Label = "Số khách *", FieldContent = partyBox };
        Grid.SetRow(partyField, 1);
        contactGrid.Children.Add(partyField);
        var dateField = new PosField { Label = "Ngày *", FieldContent = editorDatePicker };
        Grid.SetRow(dateField, 1);
        Grid.SetColumn(dateField, 1);
        contactGrid.Children.Add(dateField);
        panel.Children.Add(contactGrid);

        var timeGrid = new Grid { ColumnSpacing = 10 };
        timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        timeGrid.Children.Add(new PosField { Label = "Giờ bắt đầu (HH:mm) *", FieldContent = startBox });
        var endField = new PosField { Label = "Giờ kết thúc (HH:mm) *", FieldContent = endBox };
        Grid.SetColumn(endField, 1);
        timeGrid.Children.Add(endField);
        panel.Children.Add(timeGrid);
        panel.Children.Add(new PosField { Label = "Khu vực", FieldContent = areaCombo });
        panel.Children.Add(new PosField { Label = "Bàn chỉ định", FieldContent = tableCombo });
        panel.Children.Add(new PosField { Label = "Ghi chú", FieldContent = noteBox });
        panel.Children.Add(overridePanel);
        panel.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? (kind == ReservationKind.Waitlist ? "Thêm waitlist" : "Tạo booking mới") : $"Sửa booking · {editing.CustomerName}",
            Content = new ScrollViewer { MaxHeight = 520, Content = panel },
            PrimaryButtonText = "Lưu booking",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var dateVal = DateOnly.FromDateTime((editorDatePicker.Date ?? DateTimeOffset.Now).Date);
                var areaId = (areaCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
                var tableId = (tableCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? string.Empty;
                var source = editing?.Source ?? (kind == ReservationKind.Waitlist ? ReservationSource.WalkIn : ReservationSource.Phone);

                var error = await _model.SaveReservationAsync(
                    editing?.Id ?? string.Empty,
                    kind,
                    dateVal,
                    startBox.Text ?? string.Empty,
                    endBox.Text ?? string.Empty,
                    partyBox.Text ?? string.Empty,
                    nameBox.Text ?? string.Empty,
                    phoneBox.Text ?? string.Empty,
                    source,
                    areaId,
                    tableId,
                    noteBox.Text ?? string.Empty,
                    overrideBox.IsChecked == true,
                    overrideReasonBox.Text ?? string.Empty);

                if (!string.IsNullOrWhiteSpace(error))
                {
                    errorAlert.Message = error;
                    if (error.Contains("chồng giờ", StringComparison.OrdinalIgnoreCase) && await _model.CanOverrideConflict.Value())
                        overridePanel.Visibility = Visibility.Visible;
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnConfirmClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.TransitionStatusAsync(id, ReservationStatus.Confirmed, string.Empty);
    }

    private async void OnArrivedClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.TransitionStatusAsync(id, ReservationStatus.Arrived, string.Empty);
    }

    private async void OnCompleteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string id })
            await _model.TransitionStatusAsync(id, ReservationStatus.Completed, string.Empty);
    }

    private async void OnCancelClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ReservationRowItem row })
            await ShowTransitionReasonDialogAsync(row, ReservationStatus.Cancelled, "Hủy booking");
    }

    private async void OnNoShowClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ReservationRowItem row })
            await ShowTransitionReasonDialogAsync(row, ReservationStatus.NoShow, "Đánh dấu No-show");
    }

    private async Task ShowTransitionReasonDialogAsync(ReservationRowItem row, ReservationStatus status, string title)
    {
        var reasonBox = CreateInput(string.Empty, "Nhập lý do bắt buộc *");
        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 8, MinWidth = 360 };
        content.Children.Add(new TextBlock { Text = $"Khách: {row.CustomerName} ({row.MaskedPhone})", FontSize = 12 });
        content.Children.Add(new PosField { Label = "Lý do *", FieldContent = reasonBox });
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = title,
            Content = content,
            PrimaryButtonText = "Xác nhận",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                await _model.TransitionStatusAsync(row.Id, status, reasonBox.Text ?? string.Empty);
                var err = await _model.ErrorMessage.Value();
                if (!string.IsNullOrWhiteSpace(err))
                {
                    errorAlert.Message = err;
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnCheckInClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ReservationRowItem row }) return;
        var tableChoices = await _model.AvailableTableChoices.Value() ?? [];

        var tableCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = tableChoices,
            DisplayMemberPath = "Label",
            SelectedItem = tableChoices.FirstOrDefault()
        };
        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 10, MinWidth = 380 };
        content.Children.Add(new TextBlock { Text = $"Check-in khách {row.CustomerName} · {row.PartySize} khách vào bán hàng.", FontSize = 12, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new PosField { Label = "Chọn bàn trống *", FieldContent = tableCombo });
        content.Children.Add(errorAlert);

        var dialog = new ContentDialog
        {
            Title = "Xếp bàn & Mở đơn",
            Content = content,
            PrimaryButtonText = "Xếp bàn",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var tableId = (tableCombo.SelectedItem as ReservationChoiceItem)?.Id ?? string.Empty;
                var error = await _model.CheckInToTableAsync(row.Id, tableId);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    errorAlert.Message = error;
                    args.Cancel = true;
                }
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnDepositClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ReservationRowItem row }) return;
        var canDeposits = await _model.CanManageDeposits.Value();
        var entries = await _model.GetDepositsAsync(row.Id);

        var historyText = entries.Count == 0
            ? "Chưa có bút toán tiền cọc."
            : string.Join("\n", entries.Select(x => $"{x.OccurredAt.LocalDateTime:dd/MM HH:mm} · {x.Type} · {Money.Format(x.Amount)} · {x.ActorName} {(string.IsNullOrWhiteSpace(x.Reason) ? "" : $"({x.Reason})")}"));

        var amountBox = CreateInput(string.Empty, "Số tiền (VND)");
        var refBox = CreateInput(string.Empty, "Mã tham chiếu (nếu chuyển khoản/thẻ)");
        var reasonBox = CreateInput(string.Empty, "Lý do (bắt buộc nếu hoàn cọc)");
        var methodCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        methodCombo.Items.Add(new ComboBoxItem { Content = "Tiền mặt", Tag = DepositTenderMethod.Cash });
        methodCombo.Items.Add(new ComboBoxItem { Content = "Chuyển khoản", Tag = DepositTenderMethod.BankTransfer });
        methodCombo.Items.Add(new ComboBoxItem { Content = "Thẻ", Tag = DepositTenderMethod.Card });
        methodCombo.SelectedIndex = 0;

        var typeCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        typeCombo.Items.Add(new ComboBoxItem { Content = "Thu cọc", Tag = DepositEntryType.Received });
        typeCombo.Items.Add(new ComboBoxItem { Content = "Hoàn cọc", Tag = DepositEntryType.Refunded });
        typeCombo.Items.Add(new ComboBoxItem { Content = "Khấu trừ cọc (No-show)", Tag = DepositEntryType.Forfeited });
        typeCombo.SelectedIndex = 0;

        var errorAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };
        var content = new StackPanel { Spacing = 10, MinWidth = 420 };
        content.Children.Add(new TextBlock { Text = $"Số dư hiện tại: {row.DepositBalanceFormatted}", FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.Bold });
        content.Children.Add(new TextBlock { Text = historyText, FontSize = 12, TextWrapping = TextWrapping.Wrap });

        if (canDeposits)
        {
            content.Children.Add(new PosField { Label = "Nghiệp vụ", FieldContent = typeCombo });
            content.Children.Add(new PosField { Label = "Phương thức", FieldContent = methodCombo });
            content.Children.Add(new PosField { Label = "Số tiền *", FieldContent = amountBox });
            content.Children.Add(new PosField { Label = "Tham chiếu", FieldContent = refBox });
            content.Children.Add(new PosField { Label = "Lý do", FieldContent = reasonBox });
            content.Children.Add(errorAlert);
        }

        var dialog = new ContentDialog
        {
            Title = $"Tiền cọc · {row.CustomerName}",
            Content = new ScrollViewer { MaxHeight = 500, Content = content },
            PrimaryButtonText = canDeposits ? "Ghi bút toán" : string.Empty,
            CloseButtonText = "Đóng",
            DefaultButton = canDeposits ? ContentDialogButton.Primary : ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (canDeposits)
        {
            dialog.PrimaryButtonClick += async (_, args) =>
            {
                var deferral = args.GetDeferral();
                try
                {
                    var type = (typeCombo.SelectedItem as ComboBoxItem)?.Tag is DepositEntryType t ? t : DepositEntryType.Received;
                    var method = (methodCombo.SelectedItem as ComboBoxItem)?.Tag is DepositTenderMethod m ? m : DepositTenderMethod.Cash;
                    var error = await _model.RecordDepositAsync(row.Id, type, amountBox.Text ?? string.Empty, method, refBox.Text ?? string.Empty, reasonBox.Text ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(error))
                    {
                        errorAlert.Message = error;
                        args.Cancel = true;
                    }
                }
                finally
                {
                    deferral.Complete();
                }
            };
        }

        await dialog.ShowAsync();
    }

    private async void OnAuditClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ReservationRowItem row }) return;
        var events = await _model.GetAuditAsync(row.Id);
        var text = events.Count == 0
            ? "Chưa có nhật ký thay đổi."
            : string.Join("\n", events.Select(x => $"{x.OccurredAt.LocalDateTime:dd/MM HH:mm} · {x.Action} · {x.Details} {(string.IsNullOrWhiteSpace(x.Reason) ? "" : $"({x.Reason})")}"));

        var dialog = new ContentDialog
        {
            Title = $"Lịch sử booking · {row.CustomerName}",
            Content = new ScrollViewer { MaxHeight = 420, Content = new TextBlock { Text = text, FontSize = 12, TextWrapping = TextWrapping.Wrap } },
            CloseButtonText = "Đóng",
            XamlRoot = XamlRoot
        };
        await dialog.ShowAsync();
    }

    private static TextBox CreateInput(string text, string placeholder) => new()
    {
        Text = text,
        PlaceholderText = placeholder,
        Style = (Style)Application.Current.Resources["PosCompactInputStyle"]
    };
}
