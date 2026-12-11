using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class DataProtectionPage : UserControl
{
    private readonly DataProtectionViewModel _viewModel;
    private DataProtectionModel _model => _viewModel.Model;
    private bool _suppress;

    public DataProtectionPage(DataProtectionViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try
        {
            await _model.InitializeAsync();
            var kind = await _model.DestinationKindInput ?? nameof(UnoBackupDestinationKind.Other);
            DestinationKindCombo.SelectedIndex = kind switch
            {
                nameof(UnoBackupDestinationKind.OneDrive) => 0,
                nameof(UnoBackupDestinationKind.GoogleDrive) => 1,
                _ => 2
            };
        }
        finally
        {
            _suppress = false;
        }
    }

    private async void OnDestinationKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (DestinationKindCombo.SelectedItem is ComboBoxItem { Tag: string kind })
            await _model.SelectDestinationKindAsync(kind);
    }
}
