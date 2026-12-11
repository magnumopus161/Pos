using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class LoginPage : UserControl
{
    public LoginPage(LoginViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Loaded += async (_, _) => await viewModel.Model.RefreshEnrollmentAsync();
    }
}
