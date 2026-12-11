using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class UserManagementPage : UserControl
{
    private readonly UserManagementViewModel _viewModel;
    private UserManagementModel _model => _viewModel.Model;

    public UserManagementPage(UserManagementViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
        => await _model.InitializeAsync();

    private async void OnSelectTabClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string text } && int.TryParse(text, out var tab))
            await _model.SelectTabAsync(tab);
    }

    private async void OnRoleSearchChanged(object sender, TextChangedEventArgs e)
        => await _model.SetRoleSearchQueryAsync(RoleSearchBox.Text ?? string.Empty);

    private async void OnAddUserClicked(object sender, RoutedEventArgs e)
        => await ShowUserDialogAsync(null);

    private async void OnEditUserClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UserAccountRow row })
            await ShowUserDialogAsync(row.Account);
    }

    private async Task ShowUserDialogAsync(UserAccount? editing)
    {
        var roleChoices = await _model.ActiveRoleChoices.Value() ?? [];

        var displayNameBox = new TextBox { Text = editing?.DisplayName ?? string.Empty, PlaceholderText = "Ví dụ: Nguyễn Văn A", Style = (Style)Application.Current.Resources["PosCompactInputStyle"] };
        var usernameBox = new TextBox { Text = editing?.Username ?? string.Empty, PlaceholderText = "Tối thiểu 3 ký tự", Style = (Style)Application.Current.Resources["PosCompactInputStyle"] };
        var passwordBox = new PasswordBox { PlaceholderText = editing is null ? "Bắt buộc" : "Để trống nếu không đổi", Style = (Style)Application.Current.Resources["PosCompactPasswordStyle"] };
        var confirmBox = new PasswordBox { PlaceholderText = "Nhập lại mật khẩu", Style = (Style)Application.Current.Resources["PosCompactPasswordStyle"] };
        var roleCombo = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = roleChoices,
            DisplayMemberPath = "Name",
            SelectedItem = editing is null
                ? roleChoices.FirstOrDefault()
                : roleChoices.FirstOrDefault(r => r.Id == editing.RoleId) ?? roleChoices.FirstOrDefault()
        };
        var activeBox = new CheckBox { Content = "Tài khoản đang hoạt động", IsChecked = editing?.IsActive ?? true };

        var displayField = new PosField { Label = "Tên hiển thị *", FieldContent = displayNameBox };
        var usernameField = new PosField { Label = "Tên đăng nhập *", FieldContent = usernameBox };
        var passwordField = new PosField { Label = editing is null ? "Mật khẩu *" : "Mật khẩu mới", FieldContent = passwordBox };
        var confirmField = new PosField { Label = "Nhập lại mật khẩu", FieldContent = confirmBox };
        var roleField = new PosField { Label = "Vai trò *", FieldContent = roleCombo };
        var formAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };

        var panel = new StackPanel { Spacing = 10, MinWidth = 400 };
        panel.Children.Add(displayField);
        panel.Children.Add(usernameField);
        panel.Children.Add(passwordField);
        panel.Children.Add(confirmField);
        panel.Children.Add(roleField);
        panel.Children.Add(activeBox);
        panel.Children.Add(formAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? "Thêm tài khoản" : $"Sửa tài khoản · {editing.DisplayName}",
            Content = new ScrollViewer { MaxHeight = 520, Content = panel },
            PrimaryButtonText = "Lưu tài khoản",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var roleId = (roleCombo.SelectedItem as RoleChoiceItem)?.Id ?? string.Empty;
                var res = await _model.SaveUserAsync(
                    editing?.Id ?? string.Empty,
                    displayNameBox.Text ?? string.Empty,
                    usernameBox.Text ?? string.Empty,
                    passwordBox.Password ?? string.Empty,
                    confirmBox.Password ?? string.Empty,
                    roleId,
                    activeBox.IsChecked == true);

                displayField.ErrorText = res.DisplayNameError;
                usernameField.ErrorText = res.UsernameError;
                passwordField.ErrorText = res.PasswordError;
                confirmField.ErrorText = res.ConfirmPasswordError;
                roleField.ErrorText = res.RoleError;
                formAlert.Message = res.FormError;

                if (!res.Success) args.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        };

        await dialog.ShowAsync();
    }

    private async void OnAddRoleClicked(object sender, RoutedEventArgs e)
        => await ShowRoleDialogAsync(null);

    private async void OnEditRoleClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UserRoleRow row })
            await ShowRoleDialogAsync(row.Role);
    }

    private async Task ShowRoleDialogAsync(RoleRecord? editing)
    {
        var selectedClaims = editing is null ? new HashSet<PosPermission>() : new HashSet<PosPermission>(editing.Claims);
        var confirmReduction = false;

        var nameBox = new TextBox { Text = editing?.Name ?? string.Empty, PlaceholderText = "Ví dụ: Quản lý ca", Style = (Style)Application.Current.Resources["PosCompactInputStyle"] };
        var descBox = new TextBox { Text = editing?.Description ?? string.Empty, PlaceholderText = "Mô tả ngắn", Style = (Style)Application.Current.Resources["PosCompactInputStyle"] };
        var activeBox = new CheckBox { Content = "Vai trò đang hoạt động", IsChecked = editing?.IsActive ?? true };

        var claimsPanel = new StackPanel { Spacing = 10 };
        foreach (var group in _model.GetPermissionGroups())
        {
            var groupBoxPanel = new StackPanel { Spacing = 4 };
            groupBoxPanel.Children.Add(new TextBlock
            {
                Text = group.Key,
                FontSize = 12,
                FontWeight = Microsoft.UI.Text.FontWeights.Bold,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentForegroundBrush"]
            });

            foreach (var def in group)
            {
                var cb = new CheckBox
                {
                    Content = $"{def.Label} ({def.Key})",
                    IsChecked = selectedClaims.Contains(def.Permission),
                    IsEnabled = _model.HasCurrentPermission(def.Permission)
                };
                cb.Checked += (_, _) => { selectedClaims.Add(def.Permission); confirmReduction = false; };
                cb.Unchecked += (_, _) => { selectedClaims.Remove(def.Permission); confirmReduction = false; };
                groupBoxPanel.Children.Add(cb);
            }
            claimsPanel.Children.Add(groupBoxPanel);
        }

        var nameField = new PosField { Label = "Tên vai trò *", FieldContent = nameBox };
        var descField = new PosField { Label = "Mô tả", FieldContent = descBox };
        var claimsField = new PosField { Label = "Phân quyền *", FieldContent = claimsPanel };
        var impactAlert = new PosAlert
        {
            Severity = PosAlertSeverity.Info,
            Message = $"Thay đổi sẽ ảnh hưởng {_model.GetAssignedAccountCount(editing?.Id)} tài khoản ở lần đăng nhập tiếp theo."
        };
        var formAlert = new PosAlert { Severity = PosAlertSeverity.Destructive };

        var panel = new StackPanel { Spacing = 10, MinWidth = 460 };
        panel.Children.Add(nameField);
        panel.Children.Add(descField);
        panel.Children.Add(activeBox);
        panel.Children.Add(claimsField);
        panel.Children.Add(impactAlert);
        panel.Children.Add(formAlert);

        var dialog = new ContentDialog
        {
            Title = editing is null ? "Thêm vai trò" : $"Sửa vai trò · {editing.Name}",
            Content = new ScrollViewer { MaxHeight = 540, Content = panel },
            PrimaryButtonText = "Lưu vai trò",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot
        };

        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                var res = await _model.SaveRoleAsync(
                    editing?.Id ?? string.Empty,
                    nameBox.Text ?? string.Empty,
                    descBox.Text ?? string.Empty,
                    activeBox.IsChecked == true,
                    selectedClaims,
                    confirmReduction);

                nameField.ErrorText = res.NameError;
                descField.ErrorText = res.DescriptionError;
                claimsField.ErrorText = res.ClaimsError;
                formAlert.Message = res.FormError;

                if (!res.Success)
                {
                    if (res.RequiresConfirmReduction)
                    {
                        confirmReduction = true;
                        dialog.PrimaryButtonText = "Xác nhận và lưu";
                    }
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

    private async void OnDeleteRoleClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: UserRoleRow row }) return;
        var dialog = new ContentDialog
        {
            Title = "Xóa vai trò?",
            Content = new TextBlock
            {
                Text = $"Vai trò \"{row.Name}\" sẽ bị xóa vĩnh viễn. Không thể xóa vai trò đang được tài khoản sử dụng.",
                TextWrapping = TextWrapping.Wrap
            },
            PrimaryButtonText = "Xóa vai trò",
            CloseButtonText = "Hủy",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await _model.DeleteRoleAsync(row.Id);
    }
}
