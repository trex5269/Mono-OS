using System;
using System.Numerics;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;

namespace MonoDesktop.Design;

/// <summary>
/// Деликатный hover-масштаб (composition-слой, GPU): PointerEntered → Scale = Factor,
/// PointerExited → 1.0. Не влияет на layout и hit-test; центр масштабирования —
/// середина элемента, поэтому «эффект отрыва» не возникает.
/// Использует единую систему <see cref="Motion"/>: длительность, кривая и
/// уважение системной настройки «уменьшить движение» общие для всего Mono.
/// Использование: xmlns:design="using:MonoDesktop.Design" → design:HoverScale.Factor="1.04"
/// </summary>
public static class HoverScale
{

    public static readonly DependencyProperty FactorProperty =
        DependencyProperty.RegisterAttached(
            "Factor", typeof(double), typeof(HoverScale),
            new PropertyMetadata(0d, OnFactorChanged));

    public static double GetFactor(DependencyObject obj)
        => (double)obj.GetValue(FactorProperty);

    public static void SetFactor(DependencyObject obj, double value)
        => obj.SetValue(FactorProperty, value);

    private static void OnFactorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            element.Loaded -= OnLoaded;
            element.Loaded += OnLoaded;
        }
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.Loaded -= OnLoaded;

            // Отписка при выгрузке: страницы пересоздаются при навигации, и без
            // этого обработчики накапливались бы на элементах (утечка подписок
            // и лишние вызовы анимации).
            element.Unloaded -= OnUnloaded;
            element.Unloaded += OnUnloaded;

            // Масштабируем из середины: центр пересчитывается при изменении размера.
            element.SizeChanged -= OnSizeChanged;
            element.SizeChanged += OnSizeChanged;
            UpdateCenterPoint(element);

            element.PointerEntered -= OnPointerEntered;
            element.PointerEntered += OnPointerEntered;
            element.PointerExited -= OnPointerExited;
            element.PointerExited += OnPointerExited;
        }
    }

    private static void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.Unloaded -= OnUnloaded;
            element.SizeChanged -= OnSizeChanged;
            element.PointerEntered -= OnPointerEntered;
            element.PointerExited -= OnPointerExited;
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            UpdateCenterPoint(element);
        }
    }

    private static void UpdateCenterPoint(FrameworkElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.CenterPoint = new Vector3(
            (float)(element.ActualWidth / 2),
            (float)(element.ActualHeight / 2),
            0f);
    }

    private static void OnPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            AnimateTo(element, (float)GetFactor(element));
        }
    }

    private static void OnPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            AnimateTo(element, 1f);
        }
    }

    private static void AnimateTo(FrameworkElement element, float targetScale)
    {
        // Единая система анимаций: длительность, кривая и уважение
        // системной настройки «уменьшить движение» — общие для всего Mono.
        Motion.AnimateHoverScale(element, targetScale);
    }
}
