using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace MonoDesktop.Controls;

/// <summary>
/// Обои Aura: базовый градиент + три «дышащих» световых пятна.
/// Позиции пятен — относительные якоря (доли размера поверхности): при любом
/// разрешении и при resize окна композиция сохраняется.
/// Анимация — тихий Storyboard на Opacity (12–22 c, AutoReverse) — GPU,
/// нагрузка на CPU практически нулевая.
/// </summary>
public sealed partial class WallpaperView : UserControl
{
    /// <summary>Относительные центры пятен (доли ширины/высоты поверхности).</summary>
    private static readonly (double Rx, double Ry)[] Anchors =
    {
        (0.78, 0.31), // Glow1 — синее, верх справа
        (0.25, 0.72), // Glow2 — тёплое, низ слева
        (0.55, 0.88), // Glow3 — фиолетовое, низ по центру
    };

    private readonly List<Storyboard> _breathing = new();
    private readonly TranslateTransform[] _transforms =
    {
        new(), new(), new(),
    };

    public WallpaperView()
    {
        InitializeComponent();

        var glows = new[] { Glow1, Glow2, Glow3 };
        for (var i = 0; i < glows.Length; i++)
        {
            glows[i].HorizontalAlignment = HorizontalAlignment.Left;
            glows[i].VerticalAlignment = VerticalAlignment.Top;
            glows[i].RenderTransform = _transforms[i];
        }

        // Поверхность-приёмник мягких теней карточек и дока.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnSizeChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Design.Shadow.RegisterReceiver(this);
        ApplyLayout();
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

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
        => ApplyLayout();

    /// <summary>Центр пятна i ставится в якорь (доля размера минус половина пятна).</summary>
    private void ApplyLayout()
    {
        var glows = new[] { Glow1, Glow2, Glow3 };
        for (var i = 0; i < glows.Length; i++)
        {
            _transforms[i].X = (Anchors[i].Rx * ActualWidth) - (glows[i].Width / 2);
            _transforms[i].Y = (Anchors[i].Ry * ActualHeight) - (glows[i].Height / 2);
        }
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
