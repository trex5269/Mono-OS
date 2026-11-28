using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Windowing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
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

        ContentFrame.Navigate(typeof(DesktopPage));

        _overlappedPresenter = AppWindow.Presenter as OverlappedPresenter;
        AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);

        WeakReferenceMessenger.Default.Register<ToggleFullScreenRequest>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleFullScreen());

        // Mono Files открывается в рабочей области (Frame) по запросу дока/меню.
        WeakReferenceMessenger.Default.Register<OpenMonoFilesMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ContentFrame
                .Navigate(typeof(MonoFiles.Pages.MonoFilesPage)));

        // «Рабочий стол»: возврат на десктоп-страницу (Esc/F11-стиль навигации).
        WeakReferenceMessenger.Default.Register<ShowDesktopMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).GoToDesktop());

        // Лаунчер приложений (сетка над доком).
        WeakReferenceMessenger.Default.Register<ToggleAppLibraryMessage>(
            this, (recipient, _) => ((ShellWindow)recipient).ToggleAppLibrary());

        // Приложение запущено из лаунчера — закрываем сетку.
        AppLibraryViewModel.AppLaunched += (_, _) => HideAppLibrary();

        // Сообщаем панели задач исходное состояние (запускаемся в полном экране).
        WeakReferenceMessenger.Default.Send(new FullScreenChangedMessage(IsFullScreen));

        // F11 без KeyboardAccelerator: у акселераторов WinUI показывает
        // всплывающую подсказку «F11» при кликах/наведении. Обычный KeyDown
        // подсказки не создаёт.
        RootGrid.KeyDown += OnRootGridKeyDown;

        Closed += (_, _) =>
        {
            // Корректно снимаем подписки на системные события темы.
            App.Services.GetRequiredService<ThemeService>().Dispose();
            Design.Shadow.UnregisterReceiver(Wallpaper);
            WeakReferenceMessenger.Default.UnregisterAll(this);
        };
    }

    private bool IsFullScreen
        => AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    private void OnRootGridKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.F11)
        {
            ToggleFullScreen();
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            // Esc: сначала закрыть лаунчер, затем Mono Files → рабочий стол.
            if (AppLibraryOverlay.Visibility == Visibility.Visible)
            {
                HideAppLibrary();
                e.Handled = true;
            }
            else if (ContentFrame.CurrentSourcePageType == typeof(MonoFiles.Pages.MonoFilesPage))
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
}
