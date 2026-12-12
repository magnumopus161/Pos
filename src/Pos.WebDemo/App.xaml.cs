using Microsoft.UI.Xaml;

namespace Pos.WebDemo;

public partial class App : Application
{
    private Window? _mainWindow;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _mainWindow = new Window
        {
            Title = "ORKOI POS · Web Demo"
        };
        _mainWindow.Content = new MainPage();
        _mainWindow.Activate();
    }
}
