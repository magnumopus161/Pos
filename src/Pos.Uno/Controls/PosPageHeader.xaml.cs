using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Pos.Uno.Controls;

public sealed partial class PosPageHeader : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PosPageHeader),
        new PropertyMetadata(string.Empty, OnTitleChanged));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(PosPageHeader),
        new PropertyMetadata(null, OnSubtitleChanged));

    public static readonly DependencyProperty HeaderActionProperty = DependencyProperty.Register(
        nameof(HeaderAction), typeof(object), typeof(PosPageHeader),
        new PropertyMetadata(null, OnHeaderActionChanged));

    public PosPageHeader()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => (string?)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public object? HeaderAction
    {
        get => GetValue(HeaderActionProperty);
        set => SetValue(HeaderActionProperty, value);
    }

    private static void OnTitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosPageHeader header)
            header.TitleTextBlock.Text = e.NewValue as string ?? string.Empty;
    }

    private static void OnSubtitleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosPageHeader header)
        {
            var subtitle = e.NewValue as string;
            header.SubtitleTextBlock.Text = subtitle ?? string.Empty;
            header.SubtitleTextBlock.Visibility = string.IsNullOrWhiteSpace(subtitle)
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
    }

    private static void OnHeaderActionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosPageHeader header)
            header.ActionPresenter.Content = e.NewValue;
    }
}
