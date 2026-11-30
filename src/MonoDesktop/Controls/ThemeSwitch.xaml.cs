using System;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using MonoDesktop.Design;

namespace MonoDesktop.Controls;

/// <summary>
/// Фирменный переключатель Light/Dark Mono (Stage 13.3).
///
/// Это НЕ ToggleSwitch: широкий стеклянный корпус, где левая половина —
/// светлая среда с солнцем, правая — ночь с луной, а между ними скользит
/// большая выпуклая линза. Управление:
///  · клик по любой точке капсулы;
///  · Space/Enter с клавиатуры (кнопка фокусируема);
///  · программная установка IsDark — синхронизация из темы Mono.
///
/// Анимация: линза едет на composition-слое (TranslateTransform, плавная
/// кривая Mono), одновременно меняются яркости тёплого/холодного свечения.
/// При отключённом системном движении (Motion.AnimationsEnabled) состояние
/// применяется мгновенно — без «дёрганья».
/// </summary>
public sealed partial class ThemeSwitch : UserControl, INotifyPropertyChanged
{
    /// <summary>Смещение линзы между положениями Light и Dark (DIP).
    /// Свет: центр линзы на ~28% ширины; тёмный: ~81% — рядом с луной,
    /// симметрично референсу (линза прижата к «своей» половине).</summary>
    private const double LensTravel = 68;

    private const double WarmGlowLight = 0.9;
    private const double WarmGlowDark = 0.4;
    private const double CoolGlowLight = 0.4;
    private const double CoolGlowDark = 0.75;

    public event PropertyChangedEventHandler? PropertyChanged;

    public static readonly DependencyProperty IsDarkProperty =
        DependencyProperty.Register(
            nameof(IsDark), typeof(bool), typeof(ThemeSwitch),
            new PropertyMetadata(false, OnIsDarkChanged));

    /// <summary>Тёмная тема выбрана (двусторонне связано с ViewModel).</summary>
    public bool IsDark
    {
        get => (bool)GetValue(IsDarkProperty);
        set => SetValue(IsDarkProperty, value);
    }

    public ThemeSwitch()
    {
        InitializeComponent();
        ApplyState(animated: false);

        // Клавиатура: кнопка внутри уже обрабатывает Space/Enter как Click,
        // отдельные подписки не нужны — но фокус должен быть виден честно.
        Loaded += (_, _) => UpdateAutomationName();
    }

    private static void OnIsDarkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ThemeSwitch)d;
        control.ApplyState(animated: true);
        control.UpdateAutomationName();
        control.PropertyChanged?.Invoke(
            control, new PropertyChangedEventArgs(nameof(IsDark)));
    }

    private void OnSwitchClick(object sender, RoutedEventArgs e)
        => IsDark = !IsDark;

    private void UpdateAutomationName()
        => AutomationProperties.SetName(
            SwitchButton,
            IsDark ? "Тёмная тема включена. Переключить на светлую"
                   : "Светлая тема включена. Переключить на тёмную");

    /// <summary>
    /// Единое применение состояния: положение и объём линзы, сила свечения,
    /// доступность второй половины. Все значения — свойства элементов,
    /// поэтому анимация идёт по composition-пути XAML без layout-пересчёта.
    /// </summary>
    private void ApplyState(bool animated)
    {
        var lensTarget = IsDark ? LensTravel : 0;
        var warmTarget = IsDark ? WarmGlowDark : WarmGlowLight;
        var coolTarget = IsDark ? CoolGlowDark : CoolGlowLight;

        // Светлая половина в Dark заметно притухает, ночь в Light — глубже:
        // контраст половин в референсе сильный, а не размытый.
        var sunTarget = IsDark ? 0.5 : 1.0;
        var moonTarget = IsDark ? 1.0 : 0.55;

        if (!animated || !Motion.AnimationsEnabled)
        {
            LensShift.X = lensTarget;
            GlowWarm.Opacity = warmTarget;
            GlowCool.Opacity = coolTarget;
            Sun.Opacity = sunTarget;
            Moon.Opacity = moonTarget;
            return;
        }

        var duration = TimeSpan.FromMilliseconds(Motion.Durations.Normal);
        var storyboard = new Storyboard();

        storyboard.Children.Add(Animate(LensShift, "X", lensTarget, duration));
        storyboard.Children.Add(Animate(GlowWarm, "Opacity", warmTarget, duration));
        storyboard.Children.Add(Animate(GlowCool, "Opacity", coolTarget, duration));
        storyboard.Children.Add(Animate(Sun, "Opacity", sunTarget, duration));
        storyboard.Children.Add(Animate(Moon, "Opacity", moonTarget, duration));

        storyboard.Begin();
    }

    /// <summary>Одна длительность и одна кривая — как во всей системе Mono.</summary>
    private static DoubleAnimation Animate(
        DependencyObject target, string property, double to, TimeSpan duration)
    {
        var animation = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(duration),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };

        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        return animation;
    }
}
