using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MonoDesktop.Controls;

/// <summary>
/// Фирменная иконка Mono Web (Stage 13.4): стилизованная «M» в орбите.
///
/// Рисуется векторно из XAML-путей, поэтому:
///  · масштабируется без потери качества (Size в DIP, DPI учтён WinUI);
///  · автоматически принимает цвет текущей темы (ThemeResource);
///  · не требует PNG-кэша и не путается с системной иконкой браузера.
///
/// Использование: &lt;controls:MonoWebIcon Size="20"/&gt;.
/// </summary>
public sealed partial class MonoWebIcon : UserControl
{
    public static readonly DependencyProperty SizeProperty =
        DependencyProperty.Register(
            nameof(Size), typeof(double), typeof(MonoWebIcon),
            new PropertyMetadata(20d, OnSizeChanged));

    /// <summary>Сторона знака в DIP.</summary>
    public double Size
    {
        get => (double)GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    public MonoWebIcon()
    {
        InitializeComponent();
        Width = Size;
        Height = Size;
    }

    private static void OnSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is MonoWebIcon icon && e.NewValue is double size && size > 0)
        {
            icon.Width = size;
            icon.Height = size;
        }
    }
}
