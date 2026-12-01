using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Windowing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.Core;
using MonoDesktop.Platform;
using MonoDesktop.Messages;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.MonoFiles.Services;
using MonoDesktop.MonoFiles.ViewModels;
using MonoDesktop.Pages;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop;

/// <summary>
/// Главное окно оболочки: рабочая область + панель задач.
/// Запускается в полноэкранном режиме; F11 или пункт меню «Mono» переключают режим.
/// </summary>
public sealed partial class ShellWindow : Window
{
    private OverlappedPresenter? _overlappedPresenter;

    /// <summary>ViewModel лаунчера приложений (до InitializeComponent: нужен x:Bind).</summary>
    public AppLibraryViewModel AppLibraryViewModel { get; } =
        App.Services.GetRequiredService<AppLibraryViewModel>();

    /// <summary>ViewModel переключателя окон.</summary>
    public MonoFiles.ViewModels.SwitcherViewModel SwitcherViewModel { get; } =
        App.Services.GetRequiredService<MonoFiles.ViewModels.SwitcherViewModel>();

    /// <summary>ViewModel быстрых настроек и календаря (Stage 9.5).</summary>
    public ViewModels.QuickSettingsViewModel QuickSettingsViewModel { get; } =
        App.Services.GetRequiredService<ViewModels.QuickSettingsViewModel>();

    /// <summary>Сессия встроенных приложений: док и свитчер видят открытые приложения (Stage 10.1).</summary>
    private Core.MonoAppSession MonoAppSession { get; } =
        App.Services.GetRequiredService<Core.MonoAppSession>();
    private HotkeyRegistration? _hotkey;
    private Platform.SessionEndWatcher? _sessionEndWatcher;

    /// <summary>Состояние сессии: страница/папка/режим (Stage 8.2).</summary>
    private readonly Services.SessionStateService _session =
        App.Services.GetRequiredService<Services.SessionStateService>();

    /// <summary>Восстановление после аварий и жизненный цикл heartbeat (Stage 8.3.3).</summary>
    private readonly Services.RecoveryService _recovery =
        App.Services.GetRequiredService<Services.RecoveryService>();

    public ShellWindow()
    {
        InitializeComponent();

        Title = "Mono OS";

        // Обои — приёмник мягких теней карточек и дока.
        Design.Shadow.RegisterReceiver(Wallpaper);

        // Единый таймер времени запускается до создания панелей.
        App.Services.GetRequiredService<ClockService>().Initialize();

        // Тема читается из реестра и применяется к корню окна ДО навигации:
        // страницы при инициализации уже должны видеть сохранённую тему.
        App.Services.GetRequiredService<ThemeService>()
            .Initialize(themeRoot: RootGrid, dispatcherQueue: DispatcherQueue.GetForCurrentThread());
        App.Services.GetRequiredService<MonoSettingsService>().Initialize();

        // Смена темы (в т.ч. живая системная) — мягкий переход содержимого.
        App.Services.GetRequiredService<ThemeService>().EffectiveThemeChanged += (_, _) =>
            Design.Motion.AnimateThemeChange(ContentFrame);

        // Док узнаёт сессию приложений: их состояние не видно Win32-монитору.
        App.Services.GetRequiredService<Services.DockService>().AppSession = MonoAppSession;

        // Recovery (Stage 8.3.3/8.3.4): оценка прошлого запуска + владение heartbeat.
        _recovery.Initialize(DispatcherQueue.GetForCurrentThread());
        var assessment = _recovery.AssessStartupAndBeginTracking();

        // Сессия (Stage 8.2.3): восстановление страницы/папки/режима.
        // Решения владельца: только Desktop/Files, fullscreen по сессии,
        // папка Files имеет приоритет над стартовой из настроек.
        var restored = _session.LoadRestored(
            wasUncleanShutdown: assessment.Health == HeartbeatHealth.PossiblyUnclean);

        // Диалоги восстановления (Stage 8.3.4): решает assessment. По умолчанию
        // стартуем на рабочем столе; восстановление применяется либо сразу
        // (чистый старт), либо по выбору пользователя в диалоге после Loaded.
        var applyOnStart = assessment.Dialog == Core.RecoveryDialogKind.None;
        if (assessment.SafeMode)
        {
            // Safe mode: пропуск восстановления. Данные не сбрасываются.
            restored = new Core.RestoredSessionState(
                MonoPage.Desktop, FilesPath: null, IsFullScreen: true);
            _session.ClearPendingFilesStartPath();
        }

        var startState = applyOnStart
            ? restored
            : new Core.RestoredSessionState(MonoPage.Desktop, FilesPath: null, IsFullScreen: true);

        // Пока пользователь не решил (диалог), исходный session.json не перезаписываем:
        // подавление включается ДО первой навигации, иначе Navigated сразу пишет снимок.
        if (assessment.Dialog != Core.RecoveryDialogKind.None)
        {
            _session.SuppressWrites = true;
        }

        ContentFrame.Navigated += OnFrameNavigated;
        ContentFrame.Navigate(startState.Page == MonoPage.Files
            ? typeof(MonoFiles.Pages.MonoFilesPage)
            : typeof(DesktopPage));

        // Показ диалога — после Loaded, через DispatcherQueue (XamlRoot готов).
        if (assessment.Dialog != Core.RecoveryDialogKind.None)
        {
            var pendingRestored = restored;
            RootGrid.Loaded += (_, _) => DispatcherQueue.TryEnqueue(
                () => ShowRecoveryDialog(assessment, pendingRestored));
        }

        // Завершение Windows: сохранение сессии + штатное завершение heartbeat
        // (без UI/ожиданий — бюджет выключения не расходуется).
        _sessionEndWatcher = Platform.SessionEndWatcher.TryCreate(() =>
        {
            _session.Save();
            _recovery.MarkCleanExit();
        });

        _overlappedPresenter = AppWindow.Presenter as OverlappedPresenter;
        AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);

        // Сессия: оконный режим восстанавливается только при чистом старте;
        // при открытом диалоге режим применит выбранное действие (8.3.4).
        if (applyOnStart && !restored.IsFullScreen)
        {
            ExitFullScreen();
        }
        _session.UpdateFullScreen(IsFullScreen);

        WeakReferenceMessenger.Default.Register<ToggleFullScreenRequest>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleFullScreen());

        // Mono Files открывается в рабочей области (Frame) по запросу дока/меню.
        WeakReferenceMessenger.Default.Register<OpenMonoFilesMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ContentFrame
                .Navigate(typeof(MonoFiles.Pages.MonoFilesPage)));

        WeakReferenceMessenger.Default.Register<OpenSettingsMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ContentFrame
                .Navigate(typeof(MonoFiles.Pages.SettingsPage)));

        // «Рабочий стол»: возврат на десктоп-страницу (Esc/F11-стиль навигации).
        WeakReferenceMessenger.Default.Register<ShowDesktopMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).GoToDesktop());

        // Лаунчер приложений (сетка над доком).
        WeakReferenceMessenger.Default.Register<ToggleAppLibraryMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleAppLibrary());

        // Переключатель окон (меню Mono / Alt+Tab после RegisterHotKey).
        WeakReferenceMessenger.Default.Register<ToggleSwitcherMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleSwitcher());

        // Панель быстрых настроек (Stage 9.5): клик по часам в панели задач.
        WeakReferenceMessenger.Default.Register<ToggleQuickSettingsMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleQuickSettings());

        // Управление окном из шапки приложения (Stage 10.1): реальные действия.
        WeakReferenceMessenger.Default.Register<WindowMinimizeRequest>(
            this, (recipient, _) => ((ShellWindow)recipient).MinimizeWindow());
        WeakReferenceMessenger.Default.Register<WindowToggleMaximizeRequest>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleMaximizeWindow());

        // «Свернуть» в шапке приложения (Stage 11.2): сворачивается ПРИЛОЖЕНИЕ,
        // а не окно оболочки. Раньше запрос уходил в Win32-минимизацию ShellWindow,
        // из-за чего исчезала вся Mono.
        WeakReferenceMessenger.Default.Register<MinimizeMonoAppMessage>(
            this, (recipient, message) => ((ShellWindow)recipient).MinimizeMonoApp(message.AppId));
        WeakReferenceMessenger.Default.Register<CloseMonoAppMessage>(
            this, (recipient, message) => ((ShellWindow)recipient).CloseMonoApp(message.AppId));

        // Встроенные приложения Mono (Stage 9.2): Id → страница оболочки.
        WeakReferenceMessenger.Default.Register<OpenMonoAppMessage>(
            this, (recipient, message) =>
                ((ShellWindow)recipient).OpenMonoApp(message.AppId));

        // Приложение запущено из лаунчера — закрываем сетку.
        AppLibraryViewModel.AppLaunched += (_, _) => HideAppLibrary();

        // Переключатель окон: активировано окно — свитчер закрывается.
        SwitcherViewModel.WindowActivated += (_, _) => HideSwitcher();

        // Ctrl+Alt+T → свитчер Mono (Alt+Tab зарезервирован системой Windows —
        // RegisterHotKey на него возвращает error 1409, проверено диагностикой).
        _hotkey = HotkeyRegistration.TryRegisterSwitcherHotkey();
        if (_hotkey is not null)
        {
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            _hotkey.HotkeyPressed += _ =>
                dispatcher?.TryEnqueue(() => ToggleSwitcher());
        }

        // Сообщаем панели задач исходное состояние (запускаемся в полном экране).
        WeakReferenceMessenger.Default.Send(new FullScreenChangedMessage(IsFullScreen));

        // F11 без KeyboardAccelerator: у акселераторов WinUI показывает
        // всплывающую подсказку «F11» при кликах/наведении. Обычный KeyDown
        // подсказки не создаёт.
        RootGrid.KeyDown += OnRootGridKeyDown;

        InitializeDockAutoHide();

        Closed += (_, _) =>
        {
            _dockHideTimer?.Stop();
            _dockHideTimer = null;

            // Незаписанная правка заметок: Unloaded страницы при закрытии окна
            // может не вызваться, поэтому дописываем явно (данные не теряются).
            try
            {
                App.Services.GetRequiredService<MonoFiles.ViewModels.NotesViewModel>()
                    .FlushPending();
            }
            catch (Exception)
            {
                // Сбой записи уже отражён в модели, выход не блокируется.
            }

            // Сессия: финальная запись ДО освобождения ресурсов.
            _session.Save();

            // Recovery: штатный выход (cleanExit=true, сброс счётчика аварий).
            _recovery.MarkCleanExit();
            _recovery.Dispose();
            _sessionEndWatcher?.Dispose();

            // Корректно снимаем подписки на системные события темы.
            App.Services.GetRequiredService<ThemeService>().Dispose();
            _hotkey?.Dispose();
            Design.Shadow.UnregisterReceiver(Wallpaper);
            WeakReferenceMessenger.Default.UnregisterAll(this);
        };
    }

    private bool IsFullScreen
        => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    // ================== Dock: автоскрытие и положение (Stage 11.3 + 13.2) ==================

    private readonly Core.DockVisibilityState _dockState = new();
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _dockHideTimer;
    private bool _dockVisible = true;
    private Microsoft.UI.Xaml.Media.Animation.Storyboard? _dockSlide;
    private bool _dockApplied;
    private double _taskbarHeight;
    private double _taskbarWidth;

    /// <summary>Текущее положение Dock (из настроек).</summary>
    private DockPosition _dockPosition = DockPosition.Bottom;

    /// <summary>
    /// Подписка на события Dock: настройки, состояние приложения, курсор.
    ///
    /// Dock — оверлей поверх рабочей области у выбранного края. На рабочем
    /// столе он закреплён и резервирует место с этой стороны (как панель
    /// задач Windows). При открытой странице (приложение, Файлы, Настройки)
    /// прячется за свой край и появляется при наведении на кромку — рабочая
    /// область получает всю площадь.
    /// </summary>
    private void InitializeDockAutoHide()
    {
        var settings = App.Services.GetRequiredService<MonoSettingsService>();
        _dockState.AutoHide = settings.DockAutoHide;
        _dockPosition = settings.DockPosition;

        // Смена настройки в Настройках/панели — сразу применяется к Dock.
        settings.PropertyChanged += OnSettingsPropertyChanged;

        // Открытие/закрытие/сворачивание приложения меняет режим Dock.
        MonoAppSession.Changed += OnAppSessionChangedForDock;

        // Таймер антимигания: решение принимает DockVisibilityState.
        _dockHideTimer = DispatcherQueue.CreateTimer();
        _dockHideTimer.Interval = TimeSpan.FromMilliseconds(40);
        _dockHideTimer.IsRepeating = true;
        _dockHideTimer.Tick += (_, _) => OnDockTick();

        _dockState.Changed += (_, _) => ApplyDockVisibility(animate: true);

        // Причина может смениться без смены видимости (Desktop → Hover):
        // событие Changed тогда не придёт, а резервирование места под Dock
        // уже другое. Раскладку пересчитываем после каждого изменения.
        _dockState.ReasonChanged += (_, _) => ApplyDockLayout();

        Taskbar.SizeChanged += OnTaskbarSizeChanged;
        Taskbar.Loaded += (_, _) =>
        {
            ApplyDockPosition(animate: false);
            OnTaskbarSizeChanged(Taskbar, null);

            // Однократное появление капсулы при старте (Stage 13.7):
            // не на каждом выезде из автоскрытия.
            Design.Motion.AnimateDockEntrance(Taskbar);
        };

        // Начальное положение применяем до первого расчёта размеров:
        // капсула должна знать ориентацию, иначе измерится неверно.
        Taskbar.ApplyPosition(_dockPosition);

        UpdateDockAppOpen();
        ApplyDockVisibility(animate: false);
        _dockHideTimer.Start();
    }

    /// <summary>
    /// Применяет положение Dock к оболочке: выравнивание капсулы, направление
    /// выезда, отступ рабочей области. Одна точка для старта и смены настройки.
    /// </summary>
    private void ApplyDockPosition(bool animate)
    {
        var margin = Core.DockLayout.Margin(_dockPosition);

        Taskbar.ApplyPosition(_dockPosition);

        // Сторона крепления капсулы внутри окна.
        switch (_dockPosition)
        {
            case DockPosition.Bottom:
                Taskbar.VerticalAlignment = VerticalAlignment.Bottom;
                Taskbar.HorizontalAlignment = HorizontalAlignment.Center;
                Taskbar.Margin = new Thickness(margin, 0, margin, margin);
                break;
            case DockPosition.Top:
                Taskbar.VerticalAlignment = VerticalAlignment.Top;
                Taskbar.HorizontalAlignment = HorizontalAlignment.Center;
                Taskbar.Margin = new Thickness(margin, margin, margin, 0);
                break;
            case DockPosition.Left:
                Taskbar.VerticalAlignment = VerticalAlignment.Center;
                Taskbar.HorizontalAlignment = HorizontalAlignment.Left;
                Taskbar.Margin = new Thickness(margin, margin, 0, margin);
                break;
            case DockPosition.Right:
                Taskbar.VerticalAlignment = VerticalAlignment.Center;
                Taskbar.HorizontalAlignment = HorizontalAlignment.Right;
                Taskbar.Margin = new Thickness(0, margin, margin, margin);
                break;
        }

        // Сдвиг скрытой панели идёт по оси ориентации.
        _dockSlide?.Stop();
        _dockSlide = null;
        TaskbarTranslate.X = 0;
        TaskbarTranslate.Y = 0;

        // Пересчёт размеров после смены ориентации — размеры поменяются
        // в следующем layout-проходе; текущий сдвиг задаём по известной толщине.
        ApplyDockVisibility(animate, force: true);
    }

    /// <summary>
    /// Тик Dock: опрос реальной позиции курсора + решение о скрытии.
    ///
    /// Опрос, а не PointerMoved: над WebView2 (отдельное HWND) события
    /// указателя в XAML не приходят, из-за чего Dock не выезжал бы на
    /// страницах браузера. GetCursorPos одинаково работает над любой
    /// страницей и не зависит от того, кто перехватил указатель.
    /// </summary>
    private void OnDockTick()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var position = Platform.WindowInterop.TryGetCursorPositionInWindow(hwnd);

        if (position is { } point)
        {
            var width = RootGrid.ActualWidth;
            var height = RootGrid.ActualHeight;
            var thickness = Core.DockLayout.IsHorizontal(_dockPosition)
                ? _taskbarHeight
                : _taskbarWidth;

            _dockState.PointerAtEdge = Core.DockLayout.IsInRevealBand(
                _dockPosition, point.X, point.Y, width, height,
                thickness + Core.DockLayout.Margin(_dockPosition), _dockVisible);
        }
        else
        {
            // Курсор вне окна — Dock не нужен, но исчезает он только по
            // правилам задержки (без резких рывков при переключении окон).
            _dockState.PointerAtEdge = false;
        }

        _dockState.Tick(DateTime.UtcNow);
    }

    private void OnSettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        var settings = App.Services.GetRequiredService<MonoSettingsService>();

        if (e.PropertyName == nameof(MonoSettingsService.DockAutoHide))
        {
            _dockState.AutoHide = settings.DockAutoHide;
        }
        else if (e.PropertyName == nameof(MonoSettingsService.DockPosition))
        {
            if (_dockPosition != settings.DockPosition)
            {
                _dockPosition = settings.DockPosition;
                ApplyDockPosition(animate: true);
            }
        }
    }

    private void OnAppSessionChangedForDock(object? sender, EventArgs e)
    {
        UpdateDockAppOpen();
        _dockState.Refresh();
    }

    /// <summary>
    /// «Открыта поверхность приложения»: любая страница, кроме рабочего стола.
    /// Файлы и Настройки тоже занимают рабочую область — Dock им не обязан
    /// висеть постоянно (но остаётся доступен у кромки).
    /// </summary>
    private void UpdateDockAppOpen()
    {
        var page = ContentFrame.CurrentSourcePageType;
        _dockState.AppOpen = page is not null && page != typeof(DesktopPage);
    }

    private void OnTaskbarSizeChanged(object sender, SizeChangedEventArgs? e)
    {
        var height = Taskbar.ActualHeight;
        var width = Taskbar.ActualWidth;

        var heightChanged = height > 0 && Math.Abs(height - _taskbarHeight) >= 0.5;
        var widthChanged = width > 0 && Math.Abs(width - _taskbarWidth) >= 0.5;

        if (!heightChanged && !widthChanged)
        {
            return;
        }

        _taskbarHeight = height;
        _taskbarWidth = width;

        // Скрытый Dock после изменения размера/DPI должен остаться скрытым
        // ровно на своей новой толщине, а не «подглядывать» из-за края.
        if (!_dockVisible && _dockSlide is null)
        {
            ApplyHiddenOffset();
        }

        ApplyDockLayout();
    }

    /// <summary>Сдвиг панели за край по оси её ориентации.</summary>
    private void ApplyHiddenOffset()
    {
        var thickness = Core.DockLayout.IsHorizontal(_dockPosition)
            ? _taskbarHeight
            : _taskbarWidth;
        var offset = Core.DockLayout.HiddenTranslation(_dockPosition, thickness + Core.DockLayout.Margin(_dockPosition));
        var sign = Core.DockLayout.IsPositiveEdgeDirection(_dockPosition) ? 1 : -1;
        var value = sign * offset;

        if (Core.DockLayout.IsHorizontal(_dockPosition))
        {
            TaskbarTranslate.Y = value;
            TaskbarTranslate.X = 0;
        }
        else
        {
            TaskbarTranslate.X = value;
            TaskbarTranslate.Y = 0;
        }
    }

    /// <summary>
    /// Показ/скрытие Dock: анимация сдвига за свой край и синхронный отступ
    /// рабочей области. Никаких Visibility-переключений — панель остаётся в
    /// дереве, поэтому hover и фокус не ломаются.
    /// </summary>
    private void ApplyDockVisibility(bool animate, bool force = false)
    {
        var visible = _dockState.Visibility;

        // Анимацию запускаем только при смене видимости, но отступ рабочей
        // области пересчитываем ВСЕГДА: причина может измениться без смены
        // видимости (Dock виден и на столе, и при наведении — но место под
        // него резервируется только на столе).
        if (!force && _dockApplied && _dockVisible == visible)
        {
            ApplyDockLayout();
            return;
        }

        _dockApplied = true;
        _dockVisible = visible;

        var thickness = Core.DockLayout.IsHorizontal(_dockPosition)
            ? _taskbarHeight
            : _taskbarWidth;
        var offset = Core.DockLayout.HiddenTranslation(_dockPosition, thickness + Core.DockLayout.Margin(_dockPosition));
        var sign = Core.DockLayout.IsPositiveEdgeDirection(_dockPosition) ? 1 : -1;
        var target = visible ? 0 : sign * offset;

        var duration = animate
            ? TimeSpan.FromMilliseconds(
                visible ? 460 : 310)
            : TimeSpan.Zero;

        var property = Core.DockLayout.IsHorizontal(_dockPosition) ? "Y" : "X";
        var from = property == "Y" ? TaskbarTranslate.Y : TaskbarTranslate.X;
        _dockSlide?.Stop();
        _dockSlide = null;

        // Смена положения во время скрытия: неактивная ось обязана быть в нуле,
        // иначе панель «улетает» по диагонали от старого положения.
        if (property == "Y")
        {
            TaskbarTranslate.X = 0;
        }
        else
        {
            TaskbarTranslate.Y = 0;
        }

        if (property == "Y")
            TaskbarTranslate.Y = target;
        else
            TaskbarTranslate.X = target;

        if (duration != TimeSpan.Zero && Math.Abs(from - target) > 0.1)
        {
            var storyboard = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
            var animation = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation
            {
                From = from,
                To = target,
                EnableDependentAnimation = true,
                FillBehavior = Microsoft.UI.Xaml.Media.Animation.FillBehavior.Stop,
                Duration = new Microsoft.UI.Xaml.Duration(duration),
                EasingFunction = new Microsoft.UI.Xaml.Media.Animation.CubicEase
                {
                    EasingMode = Microsoft.UI.Xaml.Media.Animation.EasingMode.EaseInOut,
                },
            };

            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animation, TaskbarTranslate);
            Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animation, property);
            storyboard.Children.Add(animation);
            _dockSlide = storyboard;
            storyboard.Completed += (_, _) =>
            {
                if (!ReferenceEquals(_dockSlide, storyboard))
                    return;
                _dockSlide = null;
                if (!_dockVisible)
                    ApplyHiddenOffset();
            };
            storyboard.Begin();
        }

        ApplyDockLayout();
    }

    /// <summary>
    /// Отступ рабочей области: Dock резервирует место только когда он
    /// закреплён (рабочий стол или настройка «всегда виден»). В режиме
    /// показа поверх приложения страница занимает всё окно.
    /// </summary>
    private void ApplyDockLayout()
    {
        var reserve = _dockState.ReservesLayoutSpace && _dockState.Visibility;
        var horizontal = Core.DockLayout.IsHorizontal(_dockPosition);
        var thickness = horizontal ? _taskbarHeight : _taskbarWidth;
        var margin = Core.DockLayout.ReservedThickness(reserve, thickness + Core.DockLayout.Margin(_dockPosition));

        var target = _dockPosition switch
        {
            DockPosition.Bottom => new Thickness(0, 0, 0, margin),
            DockPosition.Top => new Thickness(0, margin, 0, 0),
            DockPosition.Left => new Thickness(margin, 0, 0, 0),
            DockPosition.Right => new Thickness(0, 0, margin, 0),
            _ => new Thickness(0),
        };

        if (Math.Abs(ContentFrame.Margin.Bottom - target.Bottom) > 0.5
            || Math.Abs(ContentFrame.Margin.Top - target.Top) > 0.5
            || Math.Abs(ContentFrame.Margin.Left - target.Left) > 0.5
            || Math.Abs(ContentFrame.Margin.Right - target.Right) > 0.5)
        {
            ContentFrame.Margin = target;
        }
    }

    private void OnTaskbarPointerEntered(object sender, PointerRoutedEventArgs e)
        => _dockState.PointerAtEdge = true;

    private void OnTaskbarPointerExited(object sender, PointerRoutedEventArgs e)
    {
        // Уход с панели: не прячем мгновенно — решает задержка в тике,
        // иначе панель мигала бы при движении к её же кнопкам.
        _dockState.PointerAtEdge = false;
    }

    /// <summary>
    /// Оверлеи (лаунчер, свитчер, быстрые настройки) требуют Dock: их панели
    /// позиционируются над ним, а лаунчер открывается именно с панели.
    ///
    /// Состояние берётся из намерения, а не из Visibility: при анимации
    /// закрытия Visibility остаётся Visible до её завершения, и Dock не
    /// должен «залипнуть» показанным после закрытия панели.
    /// </summary>
    private void UpdateDockOverlay()
        => _dockState.OverlayOpen = _appLibraryOpen || _switcherOpen || _quickSettingsOpen;

    private bool _appLibraryOpen;
    private bool _switcherOpen;
    private bool _quickSettingsOpen;

    // ================== Сессия (Stage 8.2) ==================

    /// <summary>Каждая навигация Frame обновляет кэш сессии (все точки одним хуком).</summary>
    private void OnFrameNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        var page = e.SourcePageType;
        _session.UpdatePage(
            page == typeof(MonoFiles.Pages.MonoFilesPage) ? MonoPage.Files
            : page == typeof(MonoFiles.Pages.SettingsPage) ? MonoPage.Settings
            : MonoPage.Desktop);

        // Сессия встроенных приложений (Stage 10.1): док и свитчер видят,
        // какое приложение открыто, а какое — активно.
        UpdateAppSessionFromPage(page);

        // Dock (Stage 11.3): на рабочем столе он закреплён, на странице
        // приложения — прячется и появляется у нижней кромки.
        UpdateDockAppOpen();
        _dockState.Refresh();
    }

    /// <summary>
    /// Сопоставление страницы и Id приложения Mono (null — не приложение).
    /// Единственная таблица соответствий «страница ↔ приложение»: обратное
    /// направление — <see cref="ResolveMonoAppPage(string)"/>.
    /// </summary>
    private static string? AppIdFromPage(Type? page)
        => page == typeof(MonoFiles.Pages.CalculatorPage) ? MonoAppCatalog.CalculatorId
        : page == typeof(MonoFiles.Pages.NotesPage) ? MonoAppCatalog.NotesId
        : page == typeof(MonoFiles.Pages.BrowserPage) ? MonoAppCatalog.BrowserId
        : null;

    /// <summary>
    /// Обновляет сессию приложений по текущей странице. Возврат на рабочий
    /// стол (DesktopPage) НЕ закрывает приложения: они остаются открытыми в
    /// Dock (Stage 11.2), как задачи в панели задач Windows. Закрытие — только
    /// явное, кнопкой «Закрыть». Файлы/Настройки — активного приложения нет,
    /// открытые приложения остаются в доке.
    /// </summary>
    private void UpdateAppSessionFromPage(Type? page)
    {
        var appId = AppIdFromPage(page);

        if (appId is not null)
        {
            MonoAppSession.Activate(appId);
        }
        else
        {
            // Рабочий стол, Файлы, Настройки: активного приложения нет.
            MonoAppSession.Activate(null);
        }
    }

    // ================== Диалоги восстановления (Stage 8.3.4) ==================

    private bool _recoveryDialogShown;

    /// <summary>Применяет восстановление сессии: страница + режим окна.</summary>
    private void ApplySessionRestore(RestoredSessionState restored)
    {
        var targetType = restored.Page == MonoPage.Files
            ? typeof(MonoFiles.Pages.MonoFilesPage)
            : typeof(DesktopPage);

        if (ContentFrame.CurrentSourcePageType != targetType)
        {
            ContentFrame.Navigate(targetType);
        }

        if (restored.IsFullScreen != IsFullScreen)
        {
            if (restored.IsFullScreen)
            {
                EnterFullScreen();
            }
            else
            {
                ExitFullScreen();
            }

            WeakReferenceMessenger.Default.Send(new FullScreenChangedMessage(IsFullScreen));
            _session.UpdateFullScreen(IsFullScreen);
        }
    }

    /// <summary>Деградация при недоступном UI: «начать заново», данные не трогаются.</summary>
    private void DegradeToFreshStart()
    {
        try
        {
            _session.SuppressWrites = false; // далее обычная запись состояния
            _session.ClearPendingFilesStartPath();
            if (ContentFrame.CurrentSourcePageType != typeof(DesktopPage))
            {
                ContentFrame.Navigate(typeof(DesktopPage));
            }
        }
        catch (Exception)
        {
            // Даже навигация не должна ронять старт.
        }
    }

    /// <summary>
    /// Показ диалога восстановления после Loaded. Все ошибки гасятся:
    /// недоступный UI не блокирует запуск Mono.
    /// </summary>
    private void ShowRecoveryDialog(StartupAssessment assessment, RestoredSessionState restored)
    {
        if (_recoveryDialogShown)
        {
            return;
        }

        _recoveryDialogShown = true;

        try
        {
            _ = ShowRecoveryDialogAsync(assessment, restored);
        }
        catch (Exception)
        {
            DegradeToFreshStart();
        }
    }

    private async System.Threading.Tasks.Task ShowRecoveryDialogAsync(
        StartupAssessment assessment, RestoredSessionState restored)
    {
        try
        {
            var xamlRoot = RootGrid.XamlRoot;
            if (xamlRoot is null)
            {
                DegradeToFreshStart();
                return;
            }

            if (assessment.Dialog == RecoveryDialogKind.SafeMode)
            {
                var safeDialog = new ContentDialog
                {
                    XamlRoot = xamlRoot,
                    Title = "Mono несколько раз подряд завершился некорректно",
                    Content = new TextBlock
                    {
                        Text = "Можно запуститься в безопасном режиме — без восстановления "
                               + "предыдущей сессии. Настройки, файлы и закрепления не изменяются.",
                        TextWrapping = TextWrapping.Wrap,
                    },
                    PrimaryButtonText = "Безопасный режим",
                    CloseButtonText = "Обычный запуск",
                    DefaultButton = ContentDialogButton.Primary,
                };

                var result = await safeDialog.ShowAsync();
                _session.SuppressWrites = false;

                if (result == ContentDialogResult.Primary)
                {
                    // Остаёмся в safe mode на рабочем столе (уже применено при старте).
                    return;
                }

                _recovery.DisableSafeMode();
                ApplySessionRestore(restored);
                return;
            }

            // Обычный аварийный старт: восстановить сессию или начать заново.
            var dialog = new ContentDialog
            {
                XamlRoot = xamlRoot,
                Title = "Mono завершился некорректно",
                Content = new TextBlock
                {
                    Text = "Восстановить открытую страницу и папку предыдущего сеанса?",
                    TextWrapping = TextWrapping.Wrap,
                },
                PrimaryButtonText = "Восстановить сессию",
                CloseButtonText = "Начать заново",
                DefaultButton = ContentDialogButton.Primary,
            };

            var choice = await dialog.ShowAsync();
            _session.SuppressWrites = false;

            if (choice == ContentDialogResult.Primary)
            {
                ApplySessionRestore(restored);
            }
            else
            {
                // Решение владельца: session.json не изменяется и не перезаписывается —
                // просто не применяем сохранённую папку в этом запуске.
                _session.ClearPendingFilesStartPath();
            }
        }
        catch (Exception ex)
        {
            _session.SuppressWrites = false;
            // Диалог — вспомогательный UI: сбой не должен мешать работе Mono.
            Core.CrashReportStore.Write(
                Core.MonoDataPaths.Default.LogsDirectory,
                Core.CrashReportKind.StartupRecovery,
                ex.Message, ex.StackTrace,
                typeof(App).Assembly.GetName().Version?.ToString() ?? "0.1.0");
            DegradeToFreshStart();
        }
    }

    private void OnRootGridKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.F11)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            // Esc: свитчер → лаунчер → быстрые настройки → любая страница → стол.
            // Проверяем НАМЕРЕНИЕ (_*Open), а не Visibility: во время анимации
            // закрытия элемент ещё Visible, и Esc срабатывал бы повторно.
            if (_switcherOpen)
            {
                HideSwitcher();
                e.Handled = true;
                return;
            }

            if (_appLibraryOpen)
            {
                HideAppLibrary();
                e.Handled = true;
                return;
            }

            if (_quickSettingsOpen)
            {
                // Через общий HideQuickSettings: он сбрасывает намерение
                // _quickSettingsOpen. Раньше ветка Esc только анимировала
                // закрытие, флаг оставался true — Dock навсегда получал
                // OverlayOpen и переставал автоскрываться.
                HideQuickSettings();
                e.Handled = true;
                return;
            }

            // Любая не-десктопная страница (Файлы, Настройки, встроенные
            // приложения) закрывается на рабочий стол — ни одного «тупика».
            if (ContentFrame.CurrentSourcePageType is { } current
                && current != typeof(DesktopPage))
            {
                GoToDesktop();
                e.Handled = true;
            }
        }
    }

    // ================== Лаунчер приложений ==================

    private void ToggleAppLibrary()
    {
        // Намерение, а не Visibility: во время анимации закрытия элемент ещё
        // Visible, и повторный клик по кнопке не открыл бы панель заново.
        if (_appLibraryOpen)
        {
            HideAppLibrary();
        }
        else
        {
            ShowAppLibrary();
        }
    }

    private void ShowAppLibrary()
    {
        Design.Motion.AnimateOverlay(AppLibraryOverlay, show: true);
        _ = AppLibraryViewModel.LoadAsync();
        _ = AppSearchBox.Focus(FocusState.Programmatic);
        _appLibraryOpen = true;
        UpdateDockOverlay();
    }

    private void HideAppLibrary()
    {
        Design.Motion.AnimateOverlay(AppLibraryOverlay, show: false);
        AppLibraryViewModel.SearchText = string.Empty;
        AppSearchBox.Text = string.Empty;
        _appLibraryOpen = false;
        UpdateDockOverlay();
    }

    // ================== Быстрые настройки (Stage 9.5) ==================

    /// <summary>Открыть/закрыть панель быстрых настроек (клик по часам).</summary>
    private void ToggleQuickSettings()
    {
        if (_quickSettingsOpen)
        {
            HideQuickSettings();
            return;
        }

        ShowQuickSettings();
    }

    private void ShowQuickSettings()
    {
        // Свежие реальные значения при каждом открытии.
        QuickSettingsViewModel.Refresh();
        Design.Motion.AnimateOverlay(QuickSettingsOverlay, show: true);
        _quickSettingsOpen = true;
        UpdateDockOverlay();
    }

    /// <summary>
    /// Закрытие панели быстрых настроек — ЕДИНСТВЕННАЯ точка.
    /// Намерение сбрасывается здесь, поэтому Esc, клик по фону и клик по
    /// часам оставляют Dock в согласованном состоянии.
    /// </summary>
    private void HideQuickSettings()
    {
        Design.Motion.AnimateOverlay(QuickSettingsOverlay, show: false);
        _quickSettingsOpen = false;
        UpdateDockOverlay();
    }

    private void OnQuickSettingsBackdropTapped(object sender, TappedRoutedEventArgs e)
        => HideQuickSettings();

    private void OnQuickSettingsPanelTapped(object sender, TappedRoutedEventArgs e)
        => e.Handled = true;

    private void OnQuickVolumeChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        => QuickSettingsViewModel.ApplyVolume((int)e.NewValue);

    private void OnQuickSettingClick(object sender, RoutedEventArgs e)
        => QuickSettingsViewModel.ActivateCommand.Execute(
            (sender as FrameworkElement)?.DataContext as Core.QuickSettingItem);

    private void OnCalendarPreviousClick(object sender, RoutedEventArgs e)
        => QuickSettingsViewModel.PreviousMonthCommand.Execute(null);

    private void OnCalendarNextClick(object sender, RoutedEventArgs e)
        => QuickSettingsViewModel.NextMonthCommand.Execute(null);

    private void OnCalendarCurrentClick(object sender, RoutedEventArgs e)
        => QuickSettingsViewModel.GoToCurrentMonthCommand.Execute(null);

    private void OnAppLibraryBackdropTapped(object sender, TappedRoutedEventArgs e)
        => HideAppLibrary();

    private void OnAppLibraryPanelTapped(object sender, TappedRoutedEventArgs e)
        => e.Handled = true;

    private void OnAppSearchTextChanged(object sender, TextChangedEventArgs e)
        => AppLibraryViewModel.SearchText = AppSearchBox.Text;

    private void OnAppItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is AppTileItem tile)
        {
            AppLibraryViewModel.LaunchCommand.Execute(tile);
        }
    }

    private void OnAppItemLaunchClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AppTileItem tile)
        {
            AppLibraryViewModel.LaunchCommand.Execute(tile);
        }
    }

    /// <summary>Лаунчер → «Закрепить на рабочем столе» (Stage 9.1).</summary>
    private void OnAppPinDesktopClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is AppTileItem tile)
        {
            App.Services.GetRequiredService<DesktopViewModel>().PinFromLauncher(tile);
            HideAppLibrary();
        }
    }

    /// <summary>Лаунчер → «Закрепить в Dock» (переиспользует DockService через доску).</summary>
    private void OnAppPinDockClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not AppTileItem tile)
        {
            return;
        }

        try
        {
            var launchPath = tile.Entry.Kind == "Msix"
                ? $"shell:AppsFolder\\{tile.Entry.Id}"
                : tile.Entry.Id;

            // Имя и иконка — из каталога приложений: из MSIX-пути корректное
            // имя не выводится (Stage 12.1).
            App.Services.GetRequiredService<Services.DockService>()
                .Pin(launchPath, tile.Entry.Name, tile.Entry.IconPath);

            // Полоса дока перестраивается сразу (оконных событий здесь нет).
            var taskbar = App.Services.GetRequiredService<TaskbarViewModel>();
            taskbar.StatusText = $"«{tile.Entry.Name}» закреплено в Dock.";
            taskbar.RefreshDock();
            HideAppLibrary();
        }
        catch (Exception ex)
        {
            AppLibraryViewModel.StatusText = $"Не удалось закрепить в Dock: {ex.Message}";
        }
    }

    /// <summary>
    /// Возврат на рабочий стол — ГАРАНТИРОВАННО на DesktopPage.
    ///
    /// Прежняя реализация использовала Frame.GoBack(): при цепочке
    /// Калькулятор → Заметки «Домой» возвращал в Калькулятор, а не на стол.
    /// История очищается: Esc/«Домой» всегда ведут на рабочий стол.
    /// </summary>
    private void GoToDesktop()
    {
        if (ContentFrame.CurrentSourcePageType != typeof(DesktopPage))
        {
            ContentFrame.Navigate(typeof(DesktopPage));
        }

        // Навигация в Mono — «открыть/закрыть приложение», а не браузерная
        // история; очистка исключает возврат в уже закрытое приложение.
        ContentFrame.BackStack.Clear();
        ContentFrame.ForwardStack.Clear();
    }

    // ================== Встроенные приложения Mono (Stage 9.2) ==================

    /// <summary>
    /// Открывает встроенное приложение в рабочей области. Неизвестный Id
    /// (например, ярлык от будущей версии) не роняет оболочку: сообщение
    /// уходит в строку состояния панели задач.
    /// </summary>
    private void OpenMonoApp(string appId)
    {
        var target = ResolveMonoAppPage(appId);
        if (target is null)
        {
            App.Services.GetRequiredService<TaskbarViewModel>().StatusText =
                $"Приложение «{appId}» недоступно в этой версии Mono.";
            return;
        }

        if (ContentFrame.CurrentSourcePageType != target)
        {
            ContentFrame.Navigate(target);

            // Между приложениями не «ходим назад»: держать прежнюю страницу в
            // BackStack нельзя — это живой экземпляр (браузер с WebView2,
            // редактор заметок), он занимает память и продолжает работать.
            ContentFrame.BackStack.Clear();
            ContentFrame.ForwardStack.Clear();
        }
    }

    /// <summary>Id встроенного приложения → тип страницы; null — неизвестный Id.</summary>
    private static Type? ResolveMonoAppPage(string appId)
        => appId switch
        {
            MonoAppCatalog.CalculatorId => typeof(MonoFiles.Pages.CalculatorPage),
            MonoAppCatalog.NotesId => typeof(MonoFiles.Pages.NotesPage),
            MonoAppCatalog.BrowserId => typeof(MonoFiles.Pages.BrowserPage),
            _ => null,
        };

    // ================== Управление окном (Stage 10.1) ==================

    /// <summary>
    /// Свернуть встроенное приложение (Stage 11.2). Приложение — страница внутри
    /// оболочки, поэтому «свернуть» означает: убрать страницу с экрана, сохранив
    /// её открытой в Dock. Окно ShellWindow остаётся на экране и работает.
    /// </summary>
    private void MinimizeMonoApp(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return;
        }

        // Сворачиваем только то приложение, которое сейчас на экране: фоновое
        // приложение уже «в доке», и уводить пользователя с его страницы нельзя.
        var page = ResolveMonoAppPage(appId);
        if (page is not null && ContentFrame.CurrentSourcePageType == page)
        {
            // Убираем страницу с экрана; Unloaded освободит визуальные ресурсы,
            // но данные приложения (вкладки, заметки, выражение) сохранятся.
            GoToDesktop();
        }

        MonoAppSession.Minimize(appId);
    }

    /// <summary>Закрыть встроенное приложение: страница освобождает ресурсы, возврат на стол.</summary>
    private void CloseMonoApp(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return;
        }

        // Браузер: закрытые вкладки не должны грузить сеть при следующем
        // открытии. Сброс делается здесь, а не в Unloaded страницы, потому что
        // Unloaded теперь вызывается и при СВОРАЧИВАНИИ (страница уходит в док),
        // и вкладки обязаны пережить сворачивание.
        if (string.Equals(appId, MonoAppCatalog.BrowserId, StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                App.Services.GetRequiredService<BrowserViewModel>().ResetForClose();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Browser] reset failed: {ex.Message}");
            }
        }

        MonoAppSession.Close(appId);

        // Возврат на рабочий стол: страница выгружается, Unloaded освобождает ресурсы
        // (браузер закрывает WebView2, Notes дописывает текст).
        if (ContentFrame.CurrentSourcePageType == ResolveMonoAppPage(appId))
        {
            GoToDesktop();
        }
    }

    /// <summary>
    /// Свернуть окно оболочки. Используется Win32-сворачивание настоящего окна,
    /// а не скрытие содержимого: пользователь может восстановить его из панели
    /// задач Windows.
    /// </summary>
    private void MinimizeWindow()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        Platform.WindowInterop.Minimize(hwnd);
    }

    /// <summary>
    /// Развернуть/восстановить окно оболочки. Учитывает полноэкранный режим:
    /// в полноэкране переключает в оконный и обратно.
    /// </summary>
    private void ToggleMaximizeWindow()
    {
        if (IsFullScreen)
        {
            ExitFullScreen();
            WeakReferenceMessenger.Default.Send(new FullScreenChangedMessage(IsFullScreen));
            _session.UpdateFullScreen(IsFullScreen);
            return;
        }

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        if (Platform.WindowInterop.IsMaximized(hwnd))
        {
            Platform.WindowInterop.Restore(hwnd);
        }
        else
        {
            Platform.WindowInterop.Maximize(hwnd);
        }
    }

    /// <summary>Переключает полноэкранный/оконный режим и уведомляет панель задач.</summary>
    private void ToggleFullScreen()
    {
        if (IsFullScreen)
        {
            ExitFullScreen();
        }
        else
        {
            EnterFullScreen();
        }

        WeakReferenceMessenger.Default.Send(new FullScreenChangedMessage(IsFullScreen));
        _session.UpdateFullScreen(IsFullScreen);
    }

    private void EnterFullScreen()
    {
        if (!IsFullScreen)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }
    }

    private void ExitFullScreen()
    {
        if (IsFullScreen && _overlappedPresenter is not null)
        {
            _overlappedPresenter.SetBorderAndTitleBar(true, true);
            AppWindow.SetPresenter(_overlappedPresenter);
            _overlappedPresenter.Maximize();
        }
    }

    // ================== Переключатель окон ==================

    private void ToggleSwitcher()
    {
        if (_switcherOpen)
        {
            HideSwitcher();
        }
        else
        {
            ShowSwitcher();
        }
    }

    private void ShowSwitcher()
    {
        SwitcherViewModel.Refresh();
        Design.Motion.AnimateOverlay(SwitcherOverlay, show: true);
        SwitcherGrid.SelectedIndex = IndexOfForeground();
        _ = SwitcherGrid.Focus(FocusState.Programmatic);
        _switcherOpen = true;
        UpdateDockOverlay();
    }

    private void HideSwitcher()
    {
        Design.Motion.AnimateOverlay(SwitcherOverlay, show: false);
        _switcherOpen = false;
        UpdateDockOverlay();
    }

    private void OnSwitcherBackdropTapped(object sender, TappedRoutedEventArgs e)
        => HideSwitcher();

    private void OnSwitcherPanelTapped(object sender, TappedRoutedEventArgs e)
        => e.Handled = true;

    private void OnSwitcherItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is MonoFiles.ViewModels.SwitcherTileItem tile)
        {
            SwitcherViewModel.ActivateCommand.Execute(tile);
        }
    }

    private void OnSwitcherTileClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MonoFiles.ViewModels.SwitcherTileItem tile)
        {
            SwitcherViewModel.ActivateCommand.Execute(tile);
        }
    }

    private void OnSwitcherKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var count = SwitcherViewModel.Windows.Count;
        if (count == 0)
        {
            return;
        }

        switch (e.Key)
        {
            case Windows.System.VirtualKey.Left:
            case Windows.System.VirtualKey.Up:
                SwitcherGrid.SelectedIndex = Math.Max(0, SwitcherGrid.SelectedIndex - 1);
                e.Handled = true;
                break;
            case Windows.System.VirtualKey.Right:
            case Windows.System.VirtualKey.Down:
            case Windows.System.VirtualKey.Tab:
                SwitcherGrid.SelectedIndex = Math.Min(count - 1, SwitcherGrid.SelectedIndex + 1);
                e.Handled = true;
                break;
            case Windows.System.VirtualKey.Enter:
            case Windows.System.VirtualKey.Space:
                if (SwitcherGrid.SelectedItem is MonoFiles.ViewModels.SwitcherTileItem tile)
                {
                    SwitcherViewModel.ActivateCommand.Execute(tile);
                }
                e.Handled = true;
                break;
            case Windows.System.VirtualKey.Escape:
                HideSwitcher();
                e.Handled = true;
                break;
        }
    }

    /// <summary>Индекс окна переднего плана в списке свитчера.</summary>
    private int IndexOfForeground()
    {
        var fg = App.Services.GetRequiredService<WindowMonitorService>().ForegroundKey;
        for (var i = 0; i < SwitcherViewModel.Windows.Count; i++)
        {
            if (SwitcherViewModel.Windows[i].Hwnd == fg)
            {
                return i;
            }
        }

        return 0;
    }
}
