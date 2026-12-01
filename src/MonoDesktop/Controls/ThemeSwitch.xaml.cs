using System;
using System.ComponentModel;
using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using MonoDesktop.Design;
using Windows.Foundation;

namespace MonoDesktop.Controls;

public sealed partial class ThemeSwitch : UserControl, INotifyPropertyChanged
{
    private bool _vertical;
    private const float HorizontalTravel = 110;
    private const float VerticalTravel = 66;
    private uint? _pointerId;
    private float _grab;
    private float _progress;
    private bool _moved;
    private Storyboard? _slide;
    private float Travel => _vertical ? VerticalTravel : HorizontalTravel;

    public event PropertyChangedEventHandler? PropertyChanged;

    public static readonly DependencyProperty IsDarkProperty =
        DependencyProperty.Register(nameof(IsDark), typeof(bool), typeof(ThemeSwitch),
            new PropertyMetadata(false, OnIsDarkChanged));

    public bool IsDark
    {
        get => (bool)GetValue(IsDarkProperty);
        set => SetValue(IsDarkProperty, value);
    }

    public ThemeSwitch()
    {
        InitializeComponent();
        UpdateAutomationName();
    }

    public void ApplyOrientation(bool vertical)
    {
        _pointerId = null;
        _vertical = vertical;
        SwitchButton.Width = vertical ? 64 : 184;
        SwitchButton.Height = vertical ? 140 : 64;
        var end = vertical ? new Point(0, 1) : new Point(1, 0);
        TrackTint.EndPoint = end;
        NightTint.EndPoint = end;
        Place(Lens, vertical ? 7 : 12, vertical ? 12 : 7);
        Place(Sun, vertical ? 20 : 25, vertical ? 25 : 20);
        Place(Moon, vertical ? 20 : 135, vertical ? 91 : 20);
        ApplyState(animate: false);
    }

    private static void Place(FrameworkElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
    }

    private static void OnIsDarkChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var control = (ThemeSwitch)sender;
        control.ApplyState(animate: true);
        control.UpdateAutomationName();
        control.PropertyChanged?.Invoke(control, new PropertyChangedEventArgs(nameof(IsDark)));
    }

    private void OnSwitchClick(object sender, RoutedEventArgs e)
        => IsDark = !IsDark;

    private float PointerAxis(PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(SwitchButton).Position;
        return (float)(_vertical ? point.Y : point.X);
    }

    private void OnDragPressed(object sender, PointerRoutedEventArgs e)
    {
        if (_pointerId.HasValue || !e.GetCurrentPoint(SwitchButton).Properties.IsLeftButtonPressed
            || sender is not UIElement surface || !surface.CapturePointer(e.Pointer))
            return;

        _pointerId = e.Pointer.PointerId;
        _grab = PointerAxis(e);
        _moved = false;
        _progress = IsDark ? 1 : 0;
        SwitchButton.Focus(FocusState.Pointer);
        LensShape.CenterPoint = new Vector3(25, 25, 0);
        LensShape.ScaleTransition = Motion.AnimationsEnabled
            ? new Vector3Transition { Duration = TimeSpan.FromMilliseconds(Motion.Durations.Micro) }
            : null;
        if (Motion.AnimationsEnabled)
            LensShape.Scale = new Vector3(0.94f, 0.94f, 1);
        e.Handled = true;
    }

    private void OnDragMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_pointerId != e.Pointer.PointerId)
            return;

        var delta = PointerAxis(e) - _grab;
        if (!_moved && Math.Abs(delta) >= 4)
        {
            _moved = true;
            _slide?.Stop();
            _slide = null;
        }
        if (!_moved)
            return;

        _progress = Math.Clamp((IsDark ? 1f : 0f) + delta / Travel, 0, 1);
        MoveLens(_progress);
        if (Motion.AnimationsEnabled)
        {
            var stretch = 1 + 0.16f * MathF.Sin(MathF.PI * _progress);
            LensShape.Scale = _vertical
                ? new Vector3(1 / stretch, stretch, 1)
                : new Vector3(stretch, 1 / stretch, 1);
        }
        e.Handled = true;
    }

    private void OnDragReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_pointerId != e.Pointer.PointerId)
            return;

        OnDragMoved(sender, e);
        _pointerId = null;
        ((UIElement)sender).ReleasePointerCapture(e.Pointer);
        var target = _moved ? _progress >= 0.5f : !IsDark;
        if (target == IsDark)
            ApplyState(animate: true);
        else
            IsDark = target;
        e.Handled = true;
    }

    private void OnDragCanceled(object sender, PointerRoutedEventArgs e)
    {
        if (_pointerId != e.Pointer.PointerId)
            return;

        _pointerId = null;
        ApplyState(animate: true);
    }

    private void MoveLens(float progress)
    {
        var offset = Travel * progress;
        LensOffset.X = _vertical ? 0 : offset;
        LensOffset.Y = _vertical ? offset : 0;
        NightShade.Opacity = progress;
    }

    private void UpdateAutomationName()
        => AutomationProperties.SetName(
            SwitchButton,
            IsDark ? "Тёмная тема включена. Переключить на светлую"
                   : "Светлая тема включена. Переключить на тёмную");

    private void ApplyState(bool animate)
    {
        var duration = TimeSpan.FromMilliseconds(520);
        var from = _vertical ? LensOffset.Y : LensOffset.X;
        var shade = NightShade.Opacity;
        var progress = IsDark ? 1f : 0f;
        _slide?.Stop();
        _slide = null;
        LensShape.ScaleTransition = animate && Motion.AnimationsEnabled
            ? new Vector3Transition { Duration = duration } : null;
        LensShape.Scale = Vector3.One;
        MoveLens(progress);
        if (!animate)
            return;

        _slide = new Storyboard();
        AddTransition(_slide, LensOffset, _vertical ? "Y" : "X", from, progress * Travel, duration);
        AddTransition(_slide, NightShade, "Opacity", shade, progress, duration);
        _slide.Begin();
    }

    private static void AddTransition(Storyboard storyboard, DependencyObject target,
        string property, double from, double to, TimeSpan duration)
    {
        var animation = new DoubleAnimation
        {
            From = from, To = to, Duration = new Duration(duration),
            FillBehavior = FillBehavior.Stop, EnableDependentAnimation = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        storyboard.Children.Add(animation);
    }
}
