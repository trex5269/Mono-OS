using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.ViewModels;
using Windows.System;

namespace MonoDesktop.MonoFiles.Pages;

/// <summary>
/// Mono Browser (Stage 9.4): WebView2 внутри оболочки Mono.
/// Профиль браузера — отдельный каталог Mono (куки/кэш не пересекаются с Edge).
/// Все ошибки загрузки показываются панелью с кнопками «Повторить»/«На главную».
/// </summary>
public sealed partial class BrowserPage : Page
{
    public BrowserViewModel ViewModel { get; }

    private bool _webReady;
    private string _pendingUrl = BrowserAddress.HomeUrl;

    public BrowserPage()
    {
        ViewModel = App.Services.GetRequiredService<BrowserViewModel>();
        InitializeComponent();

        // Свёрнутое приложение возвращается на ту же страницу, где остановилось:
        // вкладки живут в singleton-модели, а не в жизненном цикле страницы.
        _pendingUrl = ViewModel.ActiveTab.Url ?? BrowserAddress.HomeUrl;

        ViewModel.NavigationRequested += OnNavigationRequested;
        ViewModel.CommandRequested += OnCommandRequested;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Log($"Loaded: w={ActualWidth:0} h={ActualHeight:0} web={(Browser is null ? "null" : "ok")} core={(Browser.CoreWebView2 is null ? "null" : "ok")}");

        if (Browser.CoreWebView2 is null)
        {
            InitializeWebView();
        }
    }

    /// <summary>
    /// Диагностика браузера: пишет только факты (размеры/состояние/ошибки).
    /// Файл ограничен по размеру — журнал не растёт бесконечно.
    /// </summary>
    private static void Log(string message)
    {
        try
        {
            var dir = MonoDataPaths.Default.LogsDirectory;
            System.IO.Directory.CreateDirectory(dir);

            var path = System.IO.Path.Combine(dir, "browser.log");
            var info = new System.IO.FileInfo(path);
            if (info.Exists && info.Length > 256 * 1024)
            {
                System.IO.File.Delete(path); // простая ротация: старый журнал не нужен
            }

            System.IO.File.AppendAllText(path,
                $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // Диагностика не должна влиять на работу браузера.
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.NavigationRequested -= OnNavigationRequested;
        ViewModel.CommandRequested -= OnCommandRequested;

        // Закрытие приложения/вкладки не должно оставлять живой WebView2:
        // освобождаем контрол и его CoreWebView2 (память, сеть, процессы).
        try
        {
            if (Browser.CoreWebView2 is not null)
            {
                Browser.CoreWebView2.SourceChanged -= OnWebSourceChanged;
                Browser.CoreWebView2.Stop();
                Browser.Close();
            }
        }
        catch (Exception ex)
        {
            Log($"dispose failed: {ex.Message}");
        }

        _webReady = false;

        // Вкладки НЕ сбрасываются: страница выгружается и при сворачивании
        // приложения в Dock, и при уходе на рабочий стол — вкладки обязаны это
        // пережить. Сброс при настоящем закрытии выполняет оболочка
        // (ShellWindow.CloseMonoApp → BrowserViewModel.ResetForClose).
    }

    /// <summary>
    /// Инициализация WebView2. Профиль (куки/кэш) задаётся переменной окружения
    /// WEBVIEW2_USER_DATA_FOLDER до создания контрола — так он не пересекается
    /// с Edge и живёт в каталоге данных Mono. Недоступный runtime — честное
    /// сообщение, а не пустой экран.
    /// </summary>
    private async void InitializeWebView()
    {
        try
        {
            var dataFolder = MonoDataPaths.Default.BrowserUserDataDirectory;
            System.IO.Directory.CreateDirectory(dataFolder);
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", dataFolder);

            await Browser.EnsureCoreWebView2Async();

            var core = Browser.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDevToolsEnabled = false;   // обычный пользователь; DevTools не нужны
            core.Settings.IsZoomControlEnabled = true;

            // Внешние ссылки/новые окна: открываем в новой вкладке Mono, а не в Edge.
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                DispatcherQueue.TryEnqueue(() => OpenInNewTab(args.Uri));
            };

            core.SourceChanged += OnWebSourceChanged;

            _webReady = true;
            BootRing.IsActive = false;
            Log($"core ready: bounds={Browser.ActualWidth:0}x{Browser.ActualHeight:0} " +
                $"src={core.Source} canGoBack={core.CanGoBack}");
            Navigate(_pendingUrl);
        }
        catch (Exception ex)
        {
            BootRing.IsActive = false;
            Log($"init failed: {ex}");
            ShowError("Mono Browser недоступен",
                $"Не удалось запустить WebView2: {ex.Message}\n\n" +
                "Установите Microsoft Edge WebView2 Runtime и повторите попытку.");
        }
    }

    private void OnCoreInitialized(WebView2 sender, object args)
    {
        // Событие приходит при инициализации контрола; профиль уже задан выше.
        BootRing.IsActive = false;
    }

    // ================== События ViewModel ==================

    private void OnNavigationRequested(object? sender, string url)
        => DispatcherQueue.TryEnqueue(() => Navigate(url));

    private void OnCommandRequested(object? sender, BrowserCommand command)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_webReady)
            {
                return;
            }

            switch (command)
            {
                case BrowserCommand.Back:
                    if (Browser.CoreWebView2.CanGoBack)
                    {
                        Browser.CoreWebView2.GoBack();
                        ViewModel.ReportHistoryMoved(Browser.CoreWebView2.Source);
                    }
                    break;
                case BrowserCommand.Forward:
                    if (Browser.CoreWebView2.CanGoForward)
                    {
                        Browser.CoreWebView2.GoForward();
                        ViewModel.ReportHistoryMoved(Browser.CoreWebView2.Source);
                    }
                    break;
                case BrowserCommand.Refresh:
                    Browser.CoreWebView2.Reload();
                    break;
                case BrowserCommand.Stop:
                    Browser.CoreWebView2.Stop();
                    ViewModel.IsLoading = false;
                    ViewModel.LoadProgress = 0;
                    break;
            }
        });
    }

    // ================== WebView2 ==================

    private void Navigate(string url)
    {
        if (!_webReady)
        {
            _pendingUrl = url;
            return;
        }

        try
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
            Browser.CoreWebView2.Navigate(url);
        }
        catch (Exception ex)
        {
            ShowError("Не удалось открыть адрес", ex.Message);
        }
    }

    private void OpenInNewTab(string url)
    {
        ViewModel.OpenInNewTabCommand.Execute(url);
        Navigate(url);
    }

    private void OnWebNavigationStarting(WebView2 sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationStartingEventArgs args)
    {
        ErrorPanel.Visibility = Visibility.Collapsed;
        ViewModel.ReportNavigationStarting(args.Uri);
        ReloadGlyph.Text = "\uE71A"; // «стоп» на время загрузки
        Log($"nav starting: {args.Uri} bounds={Browser.ActualWidth:0}x{Browser.ActualHeight:0}");
    }

    private void OnWebNavigationCompleted(WebView2 sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs args)
    {
        ReloadGlyph.Text = "\uE72C";
        Log($"nav completed: ok={args.IsSuccess} status={args.WebErrorStatus} " +
            $"src={Browser.CoreWebView2?.Source} title={Browser.CoreWebView2?.DocumentTitle} " +
            $"bounds={Browser.ActualWidth:0}x{Browser.ActualHeight:0}");

        if (args.IsSuccess)
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
            ViewModel.ReportNavigationCompleted(
                Browser.CoreWebView2.Source,
                Browser.CoreWebView2.DocumentTitle,
                success: true,
                error: null);
            return;
        }

        var message = args.WebErrorStatus switch
        {
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.HostNameNotResolved =>
                "Не удалось найти сервер с таким именем.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.CannotConnect =>
                "Не удалось подключиться к серверу.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.Timeout =>
                "Сервер не ответил вовремя.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.Disconnected =>
                "Соединение прервано.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.ServerUnreachable =>
                "Сервер недоступен.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.CertificateIsInvalid =>
                "Ошибка сертификата безопасности.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.CertificateExpired =>
                "Срок действия сертификата истёк.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect =>
                "Сертификат выдан другому домену.",
            Microsoft.Web.WebView2.Core.CoreWebView2WebErrorStatus.OperationCanceled =>
                "Загрузка отменена.",
            _ => $"Ошибка сети ({args.WebErrorStatus}).",
        };

        ViewModel.ReportNavigationCompleted(
            Browser.CoreWebView2.Source,
            title: null,
            success: false,
            error: message);

        ShowError("Страница не загрузилась", message);
    }

    private void OnWebSourceChanged(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2SourceChangedEventArgs args)
    {
        if (_webReady && Browser.CoreWebView2 is not null)
        {
            _pendingUrl = Browser.CoreWebView2.Source;
        }
    }

    private void ShowError(string title, string detail)
    {
        ErrorTitle.Text = title;
        ErrorDetail.Text = detail;
        ErrorPanel.Visibility = Visibility.Visible;
    }

    // ================== Кнопки ==================

    private void OnBackClick(object sender, RoutedEventArgs e)
        => ViewModel.GoBackCommand.Execute(null);

    private void OnForwardClick(object sender, RoutedEventArgs e)
        => ViewModel.GoForwardCommand.Execute(null);

    private void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsLoading)
        {
            ViewModel.StopCommand.Execute(null);
        }
        else
        {
            ViewModel.RefreshCommand.Execute(null);
        }
    }

    private void OnHomeClick(object sender, RoutedEventArgs e)
        => ViewModel.GoHomeCommand.Execute(null);

    private void OnGoClick(object sender, RoutedEventArgs e)
        => ViewModel.NavigateCommand.Execute(null);

    private void OnBookmarkClick(object sender, RoutedEventArgs e)
        => ViewModel.ToggleBookmarkCommand.Execute(null);

    private void OnTogglePaneClick(object sender, RoutedEventArgs e)
        => ViewModel.ToggleSidePaneCommand.Execute(null);

    private void OnRetryClick(object sender, RoutedEventArgs e)
    {
        var url = ViewModel.ActiveTab.Url;
        if (!string.IsNullOrWhiteSpace(url))
        {
            Navigate(url);
        }
    }

    private void OnNewTabClick(object sender, RoutedEventArgs e)
        => ViewModel.NewTabCommand.Execute(null);

    private void OnTabClick(object sender, RoutedEventArgs e)
        => ViewModel.ActivateTabCommand.Execute(
            (sender as FrameworkElement)?.DataContext as BrowserTabItem);

    private void OnTabCloseClick(object sender, RoutedEventArgs e)
        => ViewModel.CloseTabCommand.Execute(
            (sender as FrameworkElement)?.DataContext as BrowserTabItem);

    private void OnBookmarkOpenClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is BrowserBookmarkDto bookmark)
        {
            ViewModel.OpenInActiveTab(bookmark.Url);
        }
    }

    private void OnBookmarkRemoveClick(object sender, RoutedEventArgs e)
        => ViewModel.RemoveBookmarkCommand.Execute(
            (sender as FrameworkElement)?.DataContext as BrowserBookmarkDto);

    private void OnHistoryOpenClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is BrowserHistoryEntry entry)
        {
            ViewModel.OpenInActiveTab(entry.Url);
        }
    }

    private void OnClearHistoryClick(object sender, RoutedEventArgs e)
        => ViewModel.ClearHistoryCommand.Execute(null);

    /// <summary>Enter в адресной строке — переход, Esc — вернуть текущий адрес.</summary>
    private void OnAddressKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.NavigateCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            ViewModel.AddressText = ViewModel.ActiveTab.Url ?? string.Empty;
            e.Handled = true;
        }
    }
}
