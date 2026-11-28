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

        // Recovery (Stage 8.3.3): оценка прошлого запуска + владение heartbeat.
        // 8.3.4 добавит диалог; сейчас решение уже вычислено (assessment).
        _recovery.Initialize(DispatcherQueue.GetForCurrentThread());
        var assessment = _recovery.AssessStartupAndBeginTracking();

        // Сессия (Stage 8.2.3): восстановление страницы/папки/режима.
        // Решения владельца: только Desktop/Files, fullscreen по сессии,
        // папка Files имеет приоритет над стартовой из настроек.
        // Safe mode (8.3.3): восстановление НЕ применяется, данные не сбрасываются.
        var restored = _session.LoadRestored(
            wasUncleanShutdown: assessment.Health == HeartbeatHealth.PossiblyUnclean);

        if (assessment.SafeMode)
        {
            restored = new MonoDesktop.Core.RestoredSessionState(
                MonoPage.Desktop, FilesPath: null, IsFullScreen: true);
        }

        ContentFrame.Navigated += OnFrameNavigated;
        ContentFrame.Navigate(restored.Page == MonoPage.Files
            ? typeof(MonoFiles.Pages.MonoFilesPage)
            : typeof(DesktopPage));

        // Завершение Windows: сохранение сессии + штатное завершение heartbeat
        // (без UI/ожиданий — бюджет выключения не расходуется).
        _sessionEndWatcher = Platform.SessionEndWatcher.TryCreate(() =>
        {
            _session.Save();
            _recovery.MarkCleanExit();
        });

        _overlappedPresenter = AppWindow.Presenter as OverlappedPresenter;
        AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);

        // Сессия: оконный режим восстанавливается, если закрылись в нём
        // (короткий визуальный скачок fullscreen→оконный — известное поведение 8.2).
        if (!restored.IsFullScreen)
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

        Closed += (_, _) =>
        {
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

    // ================== Сессия (Stage 8.2) ==================

    /// <summary>Каждая навигация Frame обновляет кэш сессии (все точки одним хуком).</summary>
    private void OnFrameNavigated(object sender, Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        var page = e.SourcePageType;
        _session.UpdatePage(
            page == typeof(MonoFiles.Pages.MonoFilesPage) ? MonoPage.Files
            : page == typeof(MonoFiles.Pages.SettingsPage) ? MonoPage.Settings
            : MonoPage.Desktop);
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
            // Esc: свитчер → лаунчер → Mono Files (возврат на рабочий стол).
            if (SwitcherOverlay.Visibility == Visibility.Visible)
            {
                HideSwitcher();
                e.Handled = true;
                return;
            }

            if (AppLibraryOverlay.Visibility == Visibility.Visible)
            {
                HideAppLibrary();
                e.Handled = true;
                return;
            }

            if (ContentFrame.CurrentSourcePageType == typeof(MonoFiles.Pages.MonoFilesPage))
            {
                GoToDesktop();
                e.Handled = true;
            }
        }
    }

    // ================== Лаунчер приложений ==================

    private void ToggleAppLibrary()
    {
        if (AppLibraryOverlay.Visibility == Visibility.Visible)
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
        AppLibraryOverlay.Visibility = Visibility.Visible;
        _ = AppLibraryViewModel.LoadAsync();
        _ = AppSearchBox.Focus(FocusState.Programmatic);
    }

    private void HideAppLibrary()
    {
        AppLibraryOverlay.Visibility = Visibility.Collapsed;
        AppLibraryViewModel.SearchText = string.Empty;
        AppSearchBox.Text = string.Empty;
    }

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

    /// <summary>Возврат на рабочий стол (Esc / пункт меню).</summary>
    private void GoToDesktop()
    {
        var currentPage = ContentFrame.CurrentSourcePageType;
        if (currentPage == typeof(DesktopPage))
        {
            return;
        }

        if (ContentFrame.CanGoBack)
        {
            ContentFrame.GoBack();
        }
        else
        {
            ContentFrame.Navigate(typeof(DesktopPage));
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
        if (SwitcherOverlay.Visibility == Visibility.Visible)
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
        SwitcherOverlay.Visibility = Visibility.Visible;
        SwitcherGrid.SelectedIndex = IndexOfForeground();
        _ = SwitcherGrid.Focus(FocusState.Programmatic);
    }

    private void HideSwitcher()
        => SwitcherOverlay.Visibility = Visibility.Collapsed;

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
