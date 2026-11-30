using System;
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

/// <summary>
/// Dock Mono (Stage 13.2): плавающая стеклянная капсула с четырьмя
/// положениями (Bottom/Top/Left/Right).
///
/// Раскладка НЕ дублируется в XAML-вариантах: одна разметка, а ориентация
/// переключается здесь — содержимое становится строкой или колонкой, блик
/// разворачивается на нужную грань. Так все состояния гарантированно
/// согласованы между собой, а оболочка управляет только позиционированием.
/// </summary>
public sealed partial class TaskbarView : UserControl
{
    private MonoDesktop.ViewModels.DockChipItem? _contextChip;
    private DockPosition _position = DockPosition.Bottom;

    /// <summary>Ориентация чипов, применённая до материализации панели ItemsControl.</summary>
    private Orientation? _pendingChipsOrientation;

    public TaskbarViewModel ViewModel { get; }

    public TaskbarView()
    {
        // Централизованный DI: ViewModel из App.Services.
        ViewModel = App.Services.GetRequiredService<TaskbarViewModel>();

        InitializeComponent();

        // Панель чипов создаётся лениво: если ApplyPosition пришёл раньше
        // первой раскладки, ориентацию доведёт следующий SizeChanged.
        AppsControl.SizeChanged += (_, _) =>
        {
            if (_pendingChipsOrientation is { } pending && AppsControl.ItemsPanelRoot is not null)
            {
                _pendingChipsOrientation = null;
                SetChipsOrientation(pending);
            }
        };

        Loaded += OnLoaded;
    }

    /// <summary>Текущее положение Dock (задаёт оболочка из настроек).</summary>
    public DockPosition Position => _position;

    /// <summary>
    /// Применяет положение: ориентация содержимого, блик и внутренние отступы.
    /// Вызывается оболочкой при старте и при смене настройки.
    /// </summary>
    public void ApplyPosition(DockPosition position)
    {
        _position = position;
        var horizontal = DockLayout.IsHorizontal(position);

        // Содержимое: строка сверху/снизу, колонка слева/справа.
        // Значения согласованы с XAML (ColumnSpacing 14, RowSpacing 10);
        // вертикальная капсула — плотнее, чтобы не съедать высоту экрана.
        ContentHost.ColumnSpacing = horizontal ? 14 : 0;
        ContentHost.RowSpacing = horizontal ? 0 : 8;

        // Стекло: блик всегда со стороны света и с той стороны, где у панели грань.
        ApplySheen(horizontal);
        ApplyPadding(horizontal);
        ApplyStrips(horizontal);
    }

    private void ApplySheen(bool horizontal)
    {
        // Свет падает сверху, поэтому у горизонтального Dock блик у верхней
        // кромки; у вертикального — вдоль внутренней грани (к центру экрана).
        if (horizontal)
        {
            Sheen.HorizontalAlignment = HorizontalAlignment.Stretch;
            Sheen.VerticalAlignment = VerticalAlignment.Top;
            Sheen.Height = double.NaN;
            Sheen.Width = double.NaN;
            Sheen.Margin = new Thickness(1);

            InnerGlow.HorizontalAlignment = HorizontalAlignment.Stretch;
            InnerGlow.VerticalAlignment = VerticalAlignment.Top;
            InnerGlow.Width = double.NaN;
            // Капсула выросла (~68 DIP): полоса блика ~25% высоты.
            InnerGlow.Height = 17;
            InnerGlow.Margin = new Thickness(2, 2, 2, 0);

            BottomReflection.HorizontalAlignment = HorizontalAlignment.Stretch;
            BottomReflection.VerticalAlignment = VerticalAlignment.Stretch;
            BottomReflection.Margin = new Thickness(1);
        }
        else
        {
            // Вертикальная капсула: блик идёт вдоль внутренней грани —
            // у левого Dock это правая грань (к центру экрана), и наоборот.
            var innerSide = _position == DockPosition.Left
                ? HorizontalAlignment.Right
                : HorizontalAlignment.Left;

            Sheen.HorizontalAlignment = innerSide;
            Sheen.VerticalAlignment = VerticalAlignment.Stretch;
            // Вертикальная капсула шире прежней (~68 DIP): блик вдоль грани
            // пропорционально горизонтальному варианту (~25% толщины).
            Sheen.Width = 22;
            Sheen.Height = double.NaN;
            Sheen.Margin = new Thickness(1);

            InnerGlow.HorizontalAlignment = innerSide;
            InnerGlow.VerticalAlignment = VerticalAlignment.Stretch;
            InnerGlow.Width = 13;
            InnerGlow.Height = double.NaN;
            InnerGlow.Margin = new Thickness(1);

            BottomReflection.HorizontalAlignment = HorizontalAlignment.Stretch;
            BottomReflection.VerticalAlignment = VerticalAlignment.Stretch;
            BottomReflection.Margin = new Thickness(1);
        }
    }

    private void ApplyPadding(bool horizontal)
    {
        // Единые отступы с XAML-капсулой (Padding="10,9"); у вертикального
        // Dock оси меняются местами — визуально тот же зазор в любой
        // ориентации, без двойных отступов (Padding задаётся только здесь
        // в рантайме, XAML-значение — стартовое для нижнего положения).
        Capsule.Padding = horizontal
            ? new Thickness(10, 9, 10, 9)
            : new Thickness(9, 10, 9, 10);
    }

    /// <summary>Группы содержимого: сверху/слева — Mono, по центру — приложения, в конце — статус.</summary>
    private void ApplyStrips(bool horizontal)
    {
        if (horizontal)
        {
            Grid.SetColumn(MonoButton, 0);
            Grid.SetRow(MonoButton, 0);
            Grid.SetColumn(AppStrip, 1);
            Grid.SetRow(AppStrip, 0);
            Grid.SetColumn(StatusStrip, 2);
            Grid.SetRow(StatusStrip, 0);

            AppStrip.Orientation = Orientation.Horizontal;
            StatusStrip.Orientation = Orientation.Horizontal;
            SetChipsOrientation(Orientation.Horizontal);
            MonoWordmark.Visibility = Visibility.Visible;
            StripDivider.Width = 1;
            StripDivider.Height = 28;
            ClockText.Orientation = Orientation.Vertical;
            return;
        }

        // Вертикальный Dock: колонка. Wordmark скрыт — капсула уже, «Mono»
        // остаётся на кнопке-монограмме, как на панели задач macOS.
        Grid.SetColumn(MonoButton, 0);
        Grid.SetRow(MonoButton, 0);
        Grid.SetColumn(AppStrip, 0);
        Grid.SetRow(AppStrip, 1);
        Grid.SetColumn(StatusStrip, 0);
        Grid.SetRow(StatusStrip, 2);

        AppStrip.Orientation = Orientation.Vertical;
        StatusStrip.Orientation = Orientation.Vertical;
        // Строка чипов обязана стать колонкой тоже: без этого чипы рисуются
        // в ряд внутри вертикальной капсулы и раздувают её до ширины экрана.
        SetChipsOrientation(Orientation.Vertical);
        MonoWordmark.Visibility = Visibility.Collapsed;
        StripDivider.Width = 28;
        StripDivider.Height = 1;
        ClockText.Orientation = Orientation.Vertical;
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
            // Вертикальная капсула компактнее: чипы чаще всего считываются
            // колонкой, плотный ритм не даёт башне съедать высоту экрана.
            panel.Spacing = orientation == Orientation.Vertical ? 3 : 6;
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
