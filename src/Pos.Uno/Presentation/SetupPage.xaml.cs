using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class SetupPage : UserControl
{
    public SetupPage(SetupViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
