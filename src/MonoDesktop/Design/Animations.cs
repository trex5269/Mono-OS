using System;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace MonoDesktop.Design;

/// <summary>
/// Подключаемые анимации входа (composition-слой, GPU — без нагрузки на CPU).
/// Использование:
///   xmlns:design="using:MonoDesktop.Design"
///   design:Animations.Entrance="True" design:Animations.EntranceDelay="80"
/// Реализация: явный запуск Offset+Opacity при Loaded (в проекции WinUI 3
/// нет CompositionAnimationGroup и свойства EasingFunction у KeyFrame-анимаций,
/// поэтому easing задаётся на ключевом кадре).
/// </summary>
public static class Animations
{
    private const int EnterDurationMs = 350;
    private const float EnterOffsetY = 16f;

    public static readonly DependencyProperty EntranceProperty =
        DependencyProperty.RegisterAttached(
            "Entrance", typeof(bool), typeof(Animations),
            new PropertyMetadata(false, OnEntranceChanged));

    public static bool GetEntrance(DependencyObject obj)
        => (bool)obj.GetValue(EntranceProperty);

    public static void SetEntrance(DependencyObject obj, bool value)
        => obj.SetValue(EntranceProperty, value);

    /// <summary>Задержка входа в миллисекундах (для каскада виджетов).</summary>
    public static readonly DependencyProperty EntranceDelayProperty =
        DependencyProperty.RegisterAttached(
            "EntranceDelay", typeof(int), typeof(Animations),
            new PropertyMetadata(0));

    public static int GetEntranceDelay(DependencyObject obj)
        => (int)obj.GetValue(EntranceDelayProperty);

    public static void SetEntranceDelay(DependencyObject obj, int value)
        => obj.SetValue(EntranceDelayProperty, value);

    private static void OnEntranceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            element.Loaded -= OnElementLoaded;
            element.Loaded += OnElementLoaded;
        }
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.Loaded -= OnElementLoaded;
            Apply(element);
        }
    }

    private static void Apply(FrameworkElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;

        // Фирменная кривая Mono OS: мягкий премиум-выезд
        var easing = compositor.CreateCubicBezierEasingFunction(
            new Vector2(0.2f, 0.8f),
            new Vector2(0.2f, 1.0f));

        int delay = GetEntranceDelay(element);
        var delayTime = TimeSpan.FromMilliseconds(delay);

        var finalOffset = visual.Offset;
        var startOffset = finalOffset + new Vector3(0f, EnterOffsetY, 0f);

        // Точка старта: на 16px ниже и невидимый
        visual.Offset = startOffset;
        visual.Opacity = 0f;

        var offsetAnim = compositor.CreateVector3KeyFrameAnimation();
        offsetAnim.InsertKeyFrame(0f, startOffset);
        offsetAnim.InsertKeyFrame(1f, finalOffset, easing);
        offsetAnim.Duration = TimeSpan.FromMilliseconds(EnterDurationMs);
        if (delay > 0)
        {
            offsetAnim.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            offsetAnim.DelayTime = delayTime;
        }
        visual.StartAnimation("Offset", offsetAnim);

        var opacityAnim = compositor.CreateScalarKeyFrameAnimation();
        opacityAnim.InsertKeyFrame(0f, 0f);
        opacityAnim.InsertKeyFrame(1f, 1f, easing);
        opacityAnim.Duration = TimeSpan.FromMilliseconds(EnterDurationMs);
        if (delay > 0)
        {
            opacityAnim.DelayBehavior = AnimationDelayBehavior.SetInitialValueBeforeDelay;
            opacityAnim.DelayTime = delayTime;
        }
        visual.StartAnimation("Opacity", opacityAnim);
    }
}
