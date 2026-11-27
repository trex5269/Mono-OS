using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace MonoDesktop.Design;

/// <summary>
/// Подключаемая мягкая тень (ThemeShadow).
/// Использование: xmlns:design="using:MonoDesktop.Design" → design:Shadow.Elevation="2".
/// Приёмник тени — элемент(ы), зарегистрированные через <see cref="RegisterReceiver"/>
/// (фон/обои позади; предки элемента приёмниками быть не могут).
/// </summary>
public static class Shadow
{
    private static readonly List<UIElement> _receivers = new();

    public static readonly DependencyProperty ElevationProperty =
        DependencyProperty.RegisterAttached(
            "Elevation", typeof(double), typeof(Shadow),
            new PropertyMetadata(0d, OnElevationChanged));

    public static double GetElevation(DependencyObject obj)
        => (double)obj.GetValue(ElevationProperty);

    public static void SetElevation(DependencyObject obj, double value)
        => obj.SetValue(ElevationProperty, value);

    /// <summary>Регистрирует поверхность, на которую отбрасываются тени (обои/фон).</summary>
    public static void RegisterReceiver(UIElement receiver)
    {
        lock (_receivers)
        {
            if (!_receivers.Contains(receiver))
            {
                _receivers.Add(receiver);
            }
        }
    }

    public static void UnregisterReceiver(UIElement receiver)
    {
        lock (_receivers)
        {
            _receivers.Remove(receiver);
        }
    }

    private static void OnElevationChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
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
        double elevation = GetElevation(element);
        if (elevation <= 0)
        {
            return;
        }

        var shadow = new ThemeShadow();
        element.Shadow = shadow;
        element.Translation = new System.Numerics.Vector3(0f, 0f, (float)(elevation * 16));

        lock (_receivers)
        {
            foreach (var receiver in _receivers)
            {
                shadow.Receivers.Add(receiver);
            }
        }
    }
}
