using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Pos.Uno.Controls;

public enum PosAlertSeverity
{
    Info,
    Positive,
    Warning,
    Destructive
}

public sealed partial class PosAlert : UserControl
{
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(
        nameof(Message), typeof(string), typeof(PosAlert),
        new PropertyMetadata(null, OnVisualStatePropertyChanged));

    public static readonly DependencyProperty SeverityProperty = DependencyProperty.Register(
        nameof(Severity), typeof(PosAlertSeverity), typeof(PosAlert),
        new PropertyMetadata(PosAlertSeverity.Info, OnVisualStatePropertyChanged));

    public PosAlert()
    {
        InitializeComponent();
    }

    public string? Message
    {
        get => (string?)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public PosAlertSeverity Severity
    {
        get => (PosAlertSeverity)GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    private static void OnVisualStatePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosAlert alert) alert.ApplyVisuals();
    }

    private void ApplyVisuals()
    {
        var text = Message;
        if (string.IsNullOrWhiteSpace(text))
        {
            AlertBorder.Visibility = Visibility.Collapsed;
            MessageBlock.Text = string.Empty;
            return;
        }

        MessageBlock.Text = text;
        AlertBorder.Visibility = Visibility.Visible;

        var resources = Application.Current?.Resources;
        if (resources is null) return;

        var (bgKey, fgKey, borderKey) = Severity switch
        {
            PosAlertSeverity.Destructive => ("DestructiveLightBrush", "DestructiveTextBrush", "DestructiveBrush"),
            PosAlertSeverity.Positive => ("PositiveLightBrush", "PositiveTextBrush", "PositiveBrush"),
            PosAlertSeverity.Warning => ("WarningLightBrush", "WarningTextBrush", "WarningBrush"),
            _ => ("InfoLightBrush", "InfoTextBrush", "InfoBrush")
        };

        if (resources.TryGetValue(bgKey, out var bg) && bg is Brush bgBrush)
            AlertBorder.Background = bgBrush;
        if (resources.TryGetValue(borderKey, out var border) && border is Brush borderBrush)
            AlertBorder.BorderBrush = borderBrush;
        if (resources.TryGetValue(fgKey, out var fg) && fg is Brush fgBrush)
            MessageBlock.Foreground = fgBrush;
    }
}
