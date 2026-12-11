using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Presentation;

public sealed partial class OnlineOrdersPage : UserControl
{
    private readonly OnlineOrdersViewModel _viewModel;
    private OnlineOrdersModel _model => _viewModel.Model;
    private bool _suppress;

    public OnlineOrdersPage(OnlineOrdersViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = viewModel;
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        _suppress = true;
        try { await _model.InitializeAsync(); }
        finally { _suppress = false; }
    }

    private async void OnMappingKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (MappingKindCombo.SelectedItem is ComboBoxItem { Tag: string kind })
            await _model.SetMappingKindAsync(kind);
    }

    private async void OnMappingInternalChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppress) return;
        if (MappingInternalCombo.SelectedItem is OnlineChoiceItem item)
            await _model.MappingInternalIdInput.UpdateAsync(_ => item.Id);
    }

    private async void OnReprocessClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OnlineOrderRow row })
            await _model.ReprocessAsync(row);
    }

    private async void OnPrepareClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OnlineOrderRow row })
            await _model.PrepareAsync(row);
    }

    private async void OnCompleteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OnlineOrderRow row })
            await _model.CompleteAsync(row);
    }

    private async void OnBeginCancelClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: OnlineOrderRow row })
            await _model.BeginCancelAsync(row);
    }
}
