using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Numerics;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using MonoDesktop.Design;
using Windows.Foundation;
using Windows.UI.ViewManagement;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using MonoDesktop.Core;
using System.Linq;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Controls;

/// <summary>Панель приложений, системный трей и переключатель темы Mono.</summary>
public sealed partial class TaskbarView : UserControl
{
    private MonoDesktop.ViewModels.DockChipItem? _contextChip;
    private DockPosition _position = DockPosition.Bottom;

    /// <summary>Ориентация чипов, применённая до материализации панели ItemsControl.</summary>
    private Orientation? _pendingChipsOrientation;

    private readonly Dictionary<Button, Grid> _chipVisuals = new();
    private readonly HashSet<Button> _magnifiedChips = new();
    private readonly Dictionary<Button, Storyboard> _chipAnimations = new();
    private readonly MonoSettingsService _settings;
    private readonly AccessibilitySettings _accessibility = new();
    private Button? _hoveredChip;
    private Button? _pressedChip;

    public TaskbarViewModel ViewModel { get; }

    public TaskbarView()
    {
        // Централизованный DI: ViewModel из App.Services.
        ViewModel = App.Services.GetRequiredService<TaskbarViewModel>();

        _settings = App.Services.GetRequiredService<MonoSettingsService>();
        InitializeComponent();

        GlassPanel.PointerMoved += OnGlassPointerMoved;
        GlassPanel.PointerExited += OnGlassPointerExited;
        ReflectionLayer.SizeChanged += (_, _) => ReflectionLayer.Clip =
            new Microsoft.UI.Xaml.Media.RectangleGeometry
            {
                Rect = new Rect(8, 3, Math.Max(0, ReflectionLayer.ActualWidth - 16),
                    Math.Max(0, ReflectionLayer.ActualHeight - 6))
            };
        AppViewport.AddHandler(PointerWheelChangedEvent,
            new PointerEventHandler(OnAppViewportWheel), handledEventsToo: true);
        AppViewport.ViewChanging += (_, _) => SetHoveredChip(null);

        // Панель чипов создаётся лениво: если ApplyPosition пришёл раньше
        // первой раскладки, ориентацию доведёт следующий SizeChanged.
        LayoutUpdated += (_, _) =>
        {
            if (_pendingChipsOrientation is { } pending && AppsControl.ItemsPanelRoot is not null)
            {
                _pendingChipsOrientation = null;
                SetChipsOrientation(pending);
            }
        };

        Loaded += OnLoaded;
        Loaded += OnLayoutLoaded;
        Unloaded += OnLayoutUnloaded;
    }

    private void OnLayoutLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdateAppExtent();
    }

    private void OnLayoutUnloaded(object sender, RoutedEventArgs e)
        => ViewModel.PropertyChanged -= OnViewModelPropertyChanged;

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TaskbarViewModel.Windows))
        {
            UpdateAppExtent();
        }
    }

    private void UpdateAppExtent()
    {
        var horizontal = DockLayout.IsHorizontal(_position);
        var appCount = ViewModel.Windows.Count;
        var showWebShortcut = !ViewModel.Windows.Any(chip => chip.IsMonoWeb);
        WebShortcut.Visibility = showWebShortcut ? Visibility.Visible : Visibility.Collapsed;
        var extent = DockLayout.AppStripExtent(appCount + (showWebShortcut ? 1 : 0));
        AppsControl.Visibility = appCount == 0 ? Visibility.Collapsed : Visibility.Visible;
        // The parent can still constrain the scrolling area on a small screen.
        AppViewport.MaxWidth = horizontal ? extent : double.PositiveInfinity;
        AppViewport.MaxHeight = horizontal ? double.PositiveInfinity : extent;
    }

    /// <summary>Текущее положение Dock (задаёт оболочка из настроек).</summary>
    public DockPosition Position => _position;

    public void ApplyPosition(DockPosition position)
    {
        SetHoveredChip(null);
        ReflectionLayer.Opacity = 0;
        _position = position;
        var horizontal = DockLayout.IsHorizontal(position);
        var orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
        var star = new GridLength(1, GridUnitType.Star);
        var auto = GridLength.Auto;
        var zero = new GridLength(0);

        DockHost.ColumnDefinitions[1].Width = horizontal ? auto : zero;
        DockHost.RowDefinitions[1].Height = horizontal ? zero : auto;
        DockHost.ColumnSpacing = horizontal ? 13 : 0;
        DockHost.RowSpacing = horizontal ? 0 : 13;
        Grid.SetColumn(ThemeToggle, horizontal ? 1 : 0);
        Grid.SetRow(ThemeToggle, horizontal ? 0 : 1);
        ThemeToggle.ApplyOrientation(vertical: !horizontal);

        GlassPanel.MinWidth = horizontal ? 0 : 80;
        GlassPanel.MinHeight = horizontal ? 80 : 0;
        ContentHost.Margin = horizontal ? new Thickness(19, 3, 19, 3) : new Thickness(3, 14, 3, 14);
        ContentHost.ColumnSpacing = horizontal ? 6 : 0;
        ContentHost.RowSpacing = horizontal ? 0 : 7;
        ContentHost.ColumnDefinitions[0].Width = horizontal ? auto : star;
        ContentHost.ColumnDefinitions[1].Width = horizontal ? star : zero;
        ContentHost.ColumnDefinitions[2].Width = horizontal ? auto : zero;
        ContentHost.RowDefinitions[0].Height = horizontal ? star : auto;
        ContentHost.RowDefinitions[1].Height = horizontal ? zero : star;
        ContentHost.RowDefinitions[2].Height = horizontal ? zero : auto;
        Grid.SetColumn(AppViewport, horizontal ? 1 : 0);
        Grid.SetRow(AppViewport, horizontal ? 0 : 1);
        Grid.SetColumn(StatusStrip, horizontal ? 2 : 0);
        Grid.SetRow(StatusStrip, horizontal ? 0 : 2);

        AppStrip.Orientation = orientation;
        var inset = DockLayout.AppStripInset;
        AppStrip.Margin = horizontal ? new Thickness(inset, 0, inset, 0) : new Thickness(0, inset, 0, inset);
        AppStrip.HorizontalAlignment = horizontal ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        AppStrip.VerticalAlignment = horizontal ? VerticalAlignment.Center : VerticalAlignment.Top;
        AppViewport.HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled;
        AppViewport.VerticalScrollBarVisibility = horizontal ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
        AppViewport.HorizontalScrollMode = horizontal ? ScrollMode.Enabled : ScrollMode.Disabled;
        AppViewport.VerticalScrollMode = horizontal ? ScrollMode.Disabled : ScrollMode.Enabled;
        StatusStrip.Orientation = orientation;
        MonoButton.HorizontalAlignment = HorizontalAlignment.Center;
        foreach (var control in StatusStrip.Children.OfType<FrameworkElement>())
            control.HorizontalAlignment = HorizontalAlignment.Center;
        AppsControl.HorizontalAlignment = HorizontalAlignment.Center;
        TrayDivider.Width = horizontal ? 1 : 29;
        TrayDivider.Height = horizontal ? 40 : 1;
        SetChipsOrientation(orientation);
        UpdateAppExtent();
    }

    private void OnAppViewportWheel(object sender, PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(AppViewport).Properties;
        if (!DockLayout.IsHorizontal(_position) || properties.IsHorizontalMouseWheel
            || AppViewport.ScrollableWidth <= 0)
        {
            return;
        }

        var offset = Math.Clamp(AppViewport.HorizontalOffset - properties.MouseWheelDelta,
            0, AppViewport.ScrollableWidth);
        AppViewport.ChangeView(offset, null, null, disableAnimation: !Motion.AnimationsEnabled);
        e.Handled = true;
    }

    private void OnGlassPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!Motion.AnimationsEnabled || _accessibility.HighContrast
            || e.Pointer.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Touch)
        {
            ReflectionLayer.Opacity = 0;
            return;
        }

        var point = e.GetCurrentPoint(ReflectionLayer).Position;
        PointerReflection.Translation = new Vector3(
            (float)(point.X - PointerReflection.Width / 2),
            (float)(point.Y - PointerReflection.Height / 2),
            0);
        ReflectionLayer.Opacity = 1;
    }

    private void OnGlassPointerExited(object sender, PointerRoutedEventArgs e)
    {
        ReflectionLayer.Opacity = 0;
        SetHoveredChip(null);
    }

    private void OnChipLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Content is not Grid content
            || content.Children.OfType<Grid>().FirstOrDefault() is not { } visual
            || !_chipVisuals.TryAdd(button, visual))
        {
            return;
        }

        visual.IsHitTestVisible = false;
        visual.RenderTransformOrigin = new Point(0.5, 0.5);
        visual.RenderTransform = new CompositeTransform();
        button.PointerEntered += OnChipPointerEntered;
        button.PointerExited += OnChipPointerExited;
        button.AddHandler(PointerPressedEvent, new PointerEventHandler(OnChipPressed), true);
        button.AddHandler(PointerReleasedEvent, new PointerEventHandler(OnChipReleased), true);
        button.PointerCanceled += OnChipReleased;
        button.PointerCaptureLost += OnChipReleased;
    }

    private void OnChipUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !_chipVisuals.Remove(button, out var visual))
        {
            return;
        }

        button.PointerEntered -= OnChipPointerEntered;
        button.PointerExited -= OnChipPointerExited;
        button.RemoveHandler(PointerPressedEvent, new PointerEventHandler(OnChipPressed));
        button.RemoveHandler(PointerReleasedEvent, new PointerEventHandler(OnChipReleased));
        button.PointerCanceled -= OnChipReleased;
        button.PointerCaptureLost -= OnChipReleased;
        if (_pressedChip == button)
        {
            _pressedChip = null;
        }

        if (_hoveredChip == button)
        {
            SetHoveredChip(null);
        }

        _magnifiedChips.Remove(button);
        if (_chipAnimations.Remove(button, out var animation))
            animation.Stop();
        visual.RenderTransform = null;
    }

    private void OnChipPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != Microsoft.UI.Input.PointerDeviceType.Touch)
        {
            SetHoveredChip((Button)sender);
        }
    }

    private void OnChipPointerExited(object sender, PointerRoutedEventArgs e)
    {
        if (ReferenceEquals(_hoveredChip, sender))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                if (ReferenceEquals(_hoveredChip, sender))
                    SetHoveredChip(null);
            });
        }
    }

    private void OnChipPressed(object sender, PointerRoutedEventArgs e)
    {
        var button = (Button)sender;
        if (e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
        {
            _pressedChip = button;
            ApplyChipMotion(button, Vector3.Zero, 0.92f);
        }
    }

    private void OnChipReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_pressedChip is { } pressed && ReferenceEquals(pressed, sender))
        {
            _pressedChip = null;
            ApplyChipMotion(pressed, Vector3.Zero, 1);
            SetHoveredChip(_hoveredChip);
        }
    }

    private void SetHoveredChip(Button? hovered)
    {
        _hoveredChip = hovered;
        var previous = _magnifiedChips.ToArray();
        _magnifiedChips.Clear();
        if (hovered is null)
        {
            ResetDepartingChips(previous);
            return;
        }

        var horizontal = DockLayout.IsHorizontal(_position);
        var origin = hovered.TransformToVisual(AppStrip).TransformPoint(new Point());
        var strength = (float)(_settings.DockMagnification / 100);
        foreach (var button in _chipVisuals.Keys)
        {
            var point = button.TransformToVisual(AppStrip).TransformPoint(new Point());
            var distance = horizontal ? point.X - origin.X : point.Y - origin.Y;
            if (Math.Abs(distance) > 125 || button == _pressedChip)
            {
                continue;
            }

            var primary = button == hovered;
            var influence = MathF.Max(0, 1 - (float)Math.Abs(distance) / 126);
            var along = primary ? 0 : Math.Sign(distance) * strength * 12 * influence;
            var inward = (primary ? 8 + strength * 5 : strength * 10 * influence)
                * (DockLayout.IsPositiveEdgeDirection(_position) ? -1 : 1);
            var offset = horizontal ? new Vector3(along, inward, 0) : new Vector3(inward, along, 0);
            ApplyChipMotion(button, offset, 1 + strength * 0.46f * influence);
            _magnifiedChips.Add(button);
        }
        ResetDepartingChips(previous);
    }

    private void ResetDepartingChips(IEnumerable<Button> previous)
    {
        foreach (var button in previous)
            if (button != _pressedChip && !_magnifiedChips.Contains(button))
                ApplyChipMotion(button, Vector3.Zero, 1);
    }

    private void ApplyChipMotion(Button button, Vector3 offset, float scale)
    {
        if (!_chipVisuals.TryGetValue(button, out var element)
            || element.RenderTransform is not CompositeTransform transform)
        {
            return;
        }

        var x = transform.TranslateX;
        var y = transform.TranslateY;
        var fromScale = transform.ScaleX;
        if (_chipAnimations.Remove(button, out var previous))
            previous.Stop();

        transform.TranslateX = offset.X;
        transform.TranslateY = offset.Y;
        transform.ScaleX = transform.ScaleY = scale;
        var duration = TimeSpan.FromMilliseconds(scale < 1 ? 145 : 310);
        var storyboard = new Storyboard();
        AddChipAnimation(storyboard, transform, nameof(transform.TranslateX), x, offset.X, duration);
        AddChipAnimation(storyboard, transform, nameof(transform.TranslateY), y, offset.Y, duration);
        AddChipAnimation(storyboard, transform, nameof(transform.ScaleX), fromScale, scale, duration);
        AddChipAnimation(storyboard, transform, nameof(transform.ScaleY), fromScale, scale, duration);
        if (storyboard.Children.Count == 0)
            return;
        _chipAnimations[button] = storyboard;
        storyboard.Begin();
    }

    private static void AddChipAnimation(Storyboard storyboard, CompositeTransform target,
        string property, double from, double to, TimeSpan duration)
    {
        if (Math.Abs(from - to) < 0.001)
            return;
        var animation = new DoubleAnimation
        {
            From = from, To = to, Duration = new Duration(duration),
            FillBehavior = FillBehavior.Stop, EnableDependentAnimation = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        storyboard.Children.Add(animation);
    }

    /// <summary>
    /// Ориентация панели чипов внутри ItemsControl. Она описана шаблоном
    /// (x:Name в ItemsPanelTemplate недоступен как поле), поэтому берём
    /// материализованный корневой панель ItemsControl — к моменту
    /// ApplyPosition (после Loaded) он уже существует. Панель может
    /// отсутствовать/null только до первой раскладки — Orientation
    /// применится при следующем SizeChanged.
    /// </summary>
    private void SetChipsOrientation(Orientation orientation)
    {
        if (AppsControl.ItemsPanelRoot is StackPanel panel)
        {
            panel.Orientation = orientation;
            panel.Spacing = DockLayout.AppSpacing;
        }
        else if (AppsControl.ItemsPanelRoot is null)
        {
            // Панель ещё не создана: отложим до следующего layout-прохода.
            _pendingChipsOrientation = orientation;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Initialize();
        Loaded -= OnLoaded;
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        // Меню закрывается автоматически при нажатии пункта.
        new AboutWindow().Activate();
    }

    private void OnAppsClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleAppLibraryMessage());

    private void OnFilesClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.OpenMonoFilesMessage());

    private void OnSettingsClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.OpenSettingsMessage());

    private void OnCalculatorClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(
            MonoDesktop.Core.MonoAppCatalog.CalculatorId));

    private void OnNotesClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(
            MonoDesktop.Core.MonoAppCatalog.NotesId));

    private void OnBrowserClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(
            MonoDesktop.Core.MonoAppCatalog.BrowserId));

    private void OnSwitcherClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleSwitcherMessage());

    private void OnDesktopClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ShowDesktopMessage());

    /// <summary>Часы/дата → панель быстрых настроек и календаря (Stage 9.5).</summary>
    private void OnClockClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleQuickSettingsMessage());

    /// <summary>
    /// Показ только применимых пунктов меню чипа (вместо Visibility-биндингов:
    /// x:Bind в ContextFlyout MenuFlyout вызывал WMC9999-краш компилятора).
    /// </summary>
    private void OnChipMenuOpening(object sender, object e)
    {
        if (sender is not MenuFlyout menu
            || (menu.Target as FrameworkElement)?.DataContext is not MonoDesktop.ViewModels.DockChipItem chip)
        {
            return;
        }

        _contextChip = chip;
        foreach (var item in menu.Items.OfType<MenuFlyoutItem>())
        {
            // Встроенное приложение Mono не имеет hwnd, но его окном служит
            // страница оболочки: «Свернуть»/«Закрыть» для него реальны (Stage 11.2).
            var canOperate = chip.HasWindow || (chip.IsMonoApp && chip.IsRunning);

            item.Visibility = item.Text switch
            {
                "Открыть" => chip.WindowKey is null
                    ? Visibility.Visible : Visibility.Collapsed,
                "Закрепить" => chip.CanPin
                    ? Visibility.Visible : Visibility.Collapsed,
                "Открепить" => chip.CanUnpin
                    ? Visibility.Visible : Visibility.Collapsed,
                "Свернуть" or "Закрыть" => canOperate
                    ? Visibility.Visible : Visibility.Collapsed,
                // «Развернуть» для страницы оболочки не имеет смысла.
                "Развернуть" => chip.HasWindow
                    ? Visibility.Visible : Visibility.Collapsed,
                _ => Visibility.Visible,
            };
        }
    }

    private void OnWindowButtonClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MonoDesktop.ViewModels.DockChipItem chip)
        {
            if (!chip.IsRunning && sender is Button button
                && _chipVisuals.TryGetValue(button, out var visual)
                && visual.Parent is FrameworkElement tile)
            {
                Motion.AnimateThemeChange(tile);
            }

            ViewModel.ActivateOrMinimizeCommand.Execute(chip);
        }
    }

    private MonoDesktop.ViewModels.DockChipItem? ChipFromMenuItem(object sender)
        => sender is MenuFlyoutItem
            ? _contextChip
            : (sender as FrameworkElement)?.DataContext as MonoDesktop.ViewModels.DockChipItem;

    private void OnWindowLaunchClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            // «Открыть» у свёрнутого Mono-приложения обязан именно открыть его
            // (а не свернуть по признаку активности) — шлём запрос напрямую.
            if (chip.IsMonoApp)
            {
                WeakReferenceMessenger.Default.Send(
                    new MonoDesktop.Messages.OpenMonoAppMessage(chip.LaunchPath));
                return;
            }

            ViewModel.ActivateOrMinimizeCommand.Execute(chip);
        }
    }

    private void OnWindowPinClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.PinRunning(chip);
        }
    }

    private void OnWindowUnpinClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.Unpin(chip);
        }
    }

    private void OnWindowMinimizeClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.MinimizeWindowCommand.Execute(chip);
        }
    }

    private void OnWindowMaximizeClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.MaximizeWindowCommand.Execute(chip);
        }
    }

    private void OnWindowCloseClick(object sender, RoutedEventArgs e)
    {
        var chip = ChipFromMenuItem(sender);
        if (chip is not null)
        {
            ViewModel.CloseWindowCommand.Execute(chip);
        }
    }

    // ================== Системный трей (Stage 7.5) ==================

    /// <summary>Слайдер не биндим напрямую: значение применяется при каждом сдвиге.</summary>
    private void OnVolumeSliderChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        ViewModel.SetVolumePercent((int)e.NewValue);
    }

    /// <summary>Открытие флайаута: слайдер синхронизируется с текущей громкостью.</summary>
    private void OnVolumeFlyoutOpening(object sender, object e)
    {
        VolumeSlider.Value = ViewModel.VolumePercent;
    }
}
