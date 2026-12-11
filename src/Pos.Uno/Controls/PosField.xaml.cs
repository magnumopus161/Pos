using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Pos.Uno.Controls;

[ContentProperty(Name = nameof(FieldContent))]
public sealed partial class PosField : UserControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(PosField),
        new PropertyMetadata(null, OnLabelChanged));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(PosField),
        new PropertyMetadata(null, OnDescriptionChanged));

    public static readonly DependencyProperty ErrorTextProperty = DependencyProperty.Register(
        nameof(ErrorText), typeof(string), typeof(PosField),
        new PropertyMetadata(null, OnErrorTextChanged));

    public static readonly DependencyProperty FieldContentProperty = DependencyProperty.Register(
        nameof(FieldContent), typeof(object), typeof(PosField),
        new PropertyMetadata(null, OnFieldContentChanged));

    public PosField()
    {
        InitializeComponent();
    }

    public string? Label
    {
        get => (string?)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string? ErrorText
    {
        get => (string?)GetValue(ErrorTextProperty);
        set => SetValue(ErrorTextProperty, value);
    }

    public object? FieldContent
    {
        get => GetValue(FieldContentProperty);
        set => SetValue(FieldContentProperty, value);
    }

    private static void OnLabelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosField field)
        {
            var text = e.NewValue as string;
            field.LabelBlock.Text = text ?? string.Empty;
            field.LabelBlock.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private static void OnDescriptionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosField field)
        {
            var text = e.NewValue as string;
            field.DescriptionBlock.Text = text ?? string.Empty;
            field.DescriptionBlock.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private static void OnErrorTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosField field)
        {
            var text = e.NewValue as string;
            field.ErrorBlock.Text = text ?? string.Empty;
            field.ErrorBlock.Visibility = string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private static void OnFieldContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PosField field)
            field.FieldContentPresenter.Content = e.NewValue;
    }
}
