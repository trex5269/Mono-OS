using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace MonoDesktop.Controls;

/// <summary>
/// Обои Aura: базовый градиент + три «дышащих» световых пятна.
/// Анимация — тихий Storyboard на Opacity (12–20 c, AutoReverse) —
/// визуально плавно, нагрузка на CPU практически нулевая.
/// </summary>
public sealed partial class WallpaperView : UserControl
{
    private readonly List<Storyboard> _breathing = new();

    public WallpaperView()
    {
        InitializeComponent();

        // Поверхность-приёмник мягких теней карточек и дока.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Design.Shadow.RegisterReceiver(this);
        StartBreathing();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Design.Shadow.UnregisterReceiver(this);
        foreach (var storyboard in _breathing)
        {
            storyboard.Stop();
        }
        _breathing.Clear();
    }

    private void StartBreathing()
    {
        // Разные периоды и сдвиги фаз — пятна движутся не синхронно.
        AnimateBreathing(Glow1, periodSeconds: 14, beginDelaySeconds: 0);
        AnimateBreathing(Glow2, periodSeconds: 18, beginDelaySeconds: 4);
        AnimateBreathing(Glow3, periodSeconds: 22, beginDelaySeconds: 9);
    }

    private void AnimateBreathing(FrameworkElement glow, int periodSeconds, double beginDelaySeconds)
    {
        var animation = new DoubleAnimation
        {
            From = 1.0,
            To = 0.72,
            Duration = new Duration(TimeSpan.FromSeconds(periodSeconds)),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            BeginTime = TimeSpan.FromSeconds(beginDelaySeconds),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };

        Storyboard.SetTarget(animation, glow);
        Storyboard.SetTargetProperty(animation, "Opacity");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        _breathing.Add(storyboard);
        storyboard.Begin();
    }
}
