using System;
using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;

namespace MonoDesktop.Controls;

/// <summary>
/// Переключатель Mono: пилюля 52x28 на базе Button — вся видимая область
/// является hitbox (у нативного ToggleSwitch интерактивная зона не совпадает
/// с видимой пилюлей, что давало нестабильные нажатия в доке).
/// Использование: IsOn="{x:Bind ViewModel.IsDarkTheme, Mode=TwoWay}".
/// </summary>
public sealed partial class MonoSwitch : UserControl, INotifyPropertyChanged
{
    private const double KnobTravel = 24; // 52 − 4 − 20 − 4

    /// <summary>Возникает при клике пользователя (не при программной установке IsOn).</summary>
    public event EventHandler<bool>? Toggled;

    public event PropertyChangedEventHandler? PropertyChanged;

    public static readonly DependencyProperty IsOnProperty =
        DependencyProperty.Register(
            nameof(IsOn), typeof(bool), typeof(MonoSwitch),
            new PropertyMetadata(false, OnIsOnChanged));

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    public Visibility OnTrackVisibility => IsOn ? Visibility.Visible : Visibility.Collapsed;

    public Visibility OffTrackVisibility => IsOn ? Visibility.Collapsed : Visibility.Visible;

    public MonoSwitch()
    {
        InitializeComponent();
        ApplyKnob(animated: false);
    }

    private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (MonoSwitch)d;
        control.ApplyKnob(animated: true);
        control.OnPropertyChanged(nameof(OnTrackVisibility));
        control.OnPropertyChanged(nameof(OffTrackVisibility));
    }

    private void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        IsOn = !IsOn;
        Toggled?.Invoke(this, IsOn);
    }

    private void ApplyKnob(bool animated)
    {
        var target = IsOn ? KnobTravel : 0;

        if (!animated)
        {
            KnobShift.X = target;
            return;
        }

        var animation = new DoubleAnimation
        {
            To = target,
            Duration = new Duration(TimeSpan.FromMilliseconds(150)),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Storyboard.SetTarget(animation, KnobShift);
        Storyboard.SetTargetProperty(animation, "X");

        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Begin();
    }

    private void OnPropertyChanged(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
