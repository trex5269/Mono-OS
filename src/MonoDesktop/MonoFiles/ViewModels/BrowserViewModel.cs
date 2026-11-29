using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>Элемент вкладки для UI (без функций в DataTemplate).</summary>
public sealed class BrowserTabItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private string _title = "Новая вкладка";
    private bool _isActive;

    public BrowserTabItem(BrowserTabState state)
    {
        State = state;
        _title = state.DisplayTitle;
    }

    public BrowserTabState State { get; }

    public string Id => State.Id;

    /// <summary>Заголовок вкладки (обновляется без пересоздания элемента).</summary>
    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    /// <summary>Вкладка активна — UI подсвечивает её.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (SetProperty(ref _isActive, value))
            {
                OnPropertyChanged(nameof(ActiveOpacity));
            }
        }
    }

    /// <summary>Активная вкладка визуально выделена (без конвертеров).</summary>
    public double ActiveOpacity => IsActive ? 1.0 : 0.62;

    public Microsoft.UI.Xaml.Visibility CloseVisibility
        => Microsoft.UI.Xaml.Visibility.Visible;
}

/// <summary>
/// Mono Browser (Stage 9.4): вкладки, адресная строка с поиском, назад/вперёд,
/// закладки и история. Модель вкладок и адресная логика — в Core (тестируемы);
/// этот VM связывает их с UI и хранилищами, а WebView2-контролом управляет страница.
/// </summary>
public partial class BrowserViewModel : ObservableObject
{
    private readonly string _bookmarksPath;
    private readonly string _historyPath;
    private readonly Func<DateTime> _clock;

    private List<BrowserBookmarkDto> _bookmarks;
    private List<BrowserHistoryEntry> _history;

    public BrowserViewModel()
        : this(
            MonoDataPaths.Default.BrowserBookmarksFile,
            MonoDataPaths.Default.BrowserHistoryFile,
            () => DateTime.UtcNow)
    {
    }

    public BrowserViewModel(string bookmarksPath, string historyPath, Func<DateTime> clock)
    {
        _bookmarksPath = bookmarksPath;
        _historyPath = historyPath;
        _clock = clock;

        _bookmarks = BrowserBookmarksStore.Load(bookmarksPath);
        _history = BrowserHistoryStore.Load(historyPath);

        SyncTabs();
        SyncBookmarks();
        SyncHistory();
    }

    /// <summary>Вкладки (модель Core).</summary>
    public BrowserTabSet TabSet { get; } = new();

    /// <summary>Активная вкладка.</summary>
    public BrowserTabState ActiveTab => TabSet.Active;

    /// <summary>Элементы вкладок для UI.</summary>
    public ObservableCollection<BrowserTabItem> Tabs { get; } = new();

    /// <summary>Закладки для UI.</summary>
    public ObservableCollection<BrowserBookmarkDto> Bookmarks { get; } = new();

    /// <summary>История для UI (свежие сверху).</summary>
    public ObservableCollection<BrowserHistoryEntry> History { get; } = new();

    /// <summary>Текст адресной строки (двусторонне).</summary>
    [ObservableProperty]
    public partial string AddressText { get; set; } = string.Empty;

    /// <summary>Статус/ошибка загрузки.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Идёт загрузка страницы.</summary>
    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    /// <summary>Прогресс загрузки 0..100 (0 — скрыть индикатор).</summary>
    [ObservableProperty]
    public partial double LoadProgress { get; set; }

    /// <summary>Можно назад (для кнопки).</summary>
    [ObservableProperty]
    public partial bool CanGoBack { get; set; }

    /// <summary>Можно вперёд (для кнопки).</summary>
    [ObservableProperty]
    public partial bool CanGoForward { get; set; }

    /// <summary>Текущий адрес в закладках.</summary>
    [ObservableProperty]
    public partial bool IsBookmarked { get; set; }

    /// <summary>Подпись кнопки закладки.</summary>
    [ObservableProperty]
    public partial string BookmarkButtonText { get; set; } = "В закладки";

    /// <summary>Показывать панель закладок/истории.</summary>
    [ObservableProperty]
    public partial bool IsSidePaneOpen { get; set; }

    /// <summary>Активная вкладка панели: «Закладки» или «История».</summary>
    [ObservableProperty]
    public partial int SidePaneIndex { get; set; }

    /// <summary>
    /// Запрос навигации для страницы (WebView2). Страница подписана и выполняет
    /// переход; VM не знает о контроле — так логика остаётся тестируемой.
    /// </summary>
    public event EventHandler<string>? NavigationRequested;

    /// <summary>Запрос назад/вперёд/обновить/стоп/домой (страница выполняет).</summary>
    public event EventHandler<BrowserCommand>? CommandRequested;

    /// <summary>Переход из адресной строки.</summary>
    [RelayCommand]
    private void Navigate()
    {
        var target = BrowserAddress.Resolve(AddressText);
        if (target.Kind == BrowserInputKind.Empty)
        {
            return;
        }

        NavigateTo(target.Uri!.ToString());
    }

    /// <summary>Переход на конкретный адрес с записью в стек.</summary>
    public void NavigateTo(string url)
    {
        ActiveTab.Navigate(url);
        AddressText = url;
        RefreshNavigationState();
        NavigationRequested?.Invoke(this, url);
    }

    /// <summary>Открывает закладку/историю в текущей вкладке.</summary>
    public void OpenInActiveTab(string url) => NavigateTo(url);

    /// <summary>Открывает адрес в новой вкладке.</summary>
    [RelayCommand]
    private void OpenInNewTab(string? url)
    {
        var target = string.IsNullOrWhiteSpace(url) ? AddressText : url;
        TabSet.AddTab();
        SyncTabs();
        NavigateTo(target);
    }

    [RelayCommand]
    private void NewTab()
    {
        TabSet.AddTab(BrowserAddress.HomeUrl);
        SyncTabs();
        AddressText = BrowserAddress.HomeUrl;
        NavigationRequested?.Invoke(this, BrowserAddress.HomeUrl);
        RefreshNavigationState();
    }

    [RelayCommand]
    private void CloseTab(BrowserTabItem? item)
    {
        if (item is null)
        {
            return;
        }

        TabSet.CloseTab(item.State);
        SyncTabs();
        AddressText = ActiveTab.Url ?? string.Empty;
        NavigationRequested?.Invoke(this, ActiveTab.Url ?? BrowserAddress.HomeUrl);
        RefreshNavigationState();
    }

    [RelayCommand]
    private void ActivateTab(BrowserTabItem? item)
    {
        if (item is null)
        {
            return;
        }

        TabSet.Activate(item.State);
        SyncTabs();
        AddressText = ActiveTab.Url ?? string.Empty;
        NavigationRequested?.Invoke(this, ActiveTab.Url ?? BrowserAddress.HomeUrl);
        RefreshNavigationState();
    }

    [RelayCommand]
    private void GoBack()
    {
        if (!ActiveTab.CanGoBack)
        {
            return;
        }

        CommandRequested?.Invoke(this, BrowserCommand.Back);
    }

    [RelayCommand]
    private void GoForward()
    {
        if (!ActiveTab.CanGoForward)
        {
            return;
        }

        CommandRequested?.Invoke(this, BrowserCommand.Forward);
    }

    [RelayCommand]
    private void Refresh()
    {
        if (ActiveTab.Url is not null)
        {
            CommandRequested?.Invoke(this, BrowserCommand.Refresh);
        }
    }

    [RelayCommand]
    private void Stop() => CommandRequested?.Invoke(this, BrowserCommand.Stop);

    [RelayCommand]
    private void GoHome() => NavigateTo(BrowserAddress.HomeUrl);

    /// <summary>
    /// Страница сообщает о начале навигации (источник истины — WebView2,
    /// а не адресная строка: редиректы и переходы по ссылкам тоже видны).
    /// </summary>
    public void ReportNavigationStarting(string url)
    {
        IsLoading = true;
        LoadProgress = 5;
        StatusText = "Загрузка…";
        AddressText = url;
        ActiveTab.Navigate(url);
        RefreshNavigationState();
    }

    public void ReportNavigationCompleted(string url, string? title, bool success, string? error)
    {
        IsLoading = false;
        LoadProgress = 0;

        if (success)
        {
            // Сначала адрес: Navigate() сбрасывает заголовок, поэтому титул
            // присваивается ПОСЛЕ — иначе в историю попадал URL вместо названия.
            ActiveTab.Navigate(url);
            ActiveTab.Title = title ?? string.Empty;
            RefreshNavigationState();
            StatusText = string.Empty;

            // История — только успешные переходы (ошибки не засоряют список).
            _history = BrowserDataLogic.AddHistory(_history, ActiveTab.DisplayTitle, url, _clock());
            PersistHistory();
            SyncHistory();
        }
        else
        {
            StatusText = string.IsNullOrWhiteSpace(error)
                ? "Не удалось загрузить страницу."
                : $"Не удалось загрузить: {error}";
        }
    }

    public void ReportProgress(double percent)
        => LoadProgress = Math.Clamp(percent, 0, 100);

    /// <summary>Страница сообщает о реальном «назад/вперёд» из WebView2.</summary>
    public void ReportHistoryMoved(string url)
    {
        AddressText = url;
        ActiveTab.Navigate(url);
        RefreshNavigationState();
    }

    /// <summary>Добавляет/убирает текущую страницу из закладок.</summary>
    [RelayCommand]
    private void ToggleBookmark()
    {
        var url = ActiveTab.Url;
        if (string.IsNullOrWhiteSpace(url) || url == "about:blank")
        {
            return;
        }

        if (BrowserDataLogic.HasBookmark(_bookmarks, url))
        {
            _bookmarks = BrowserDataLogic.RemoveBookmark(_bookmarks, url);
            StatusText = "Закладка удалена.";
        }
        else
        {
            _bookmarks = BrowserDataLogic.AddBookmark(_bookmarks, ActiveTab.DisplayTitle, url, _clock());
            StatusText = "Добавлено в закладки.";
        }

        PersistBookmarks();
        SyncBookmarks();
        RefreshBookmarkState();
    }

    [RelayCommand]
    private void RemoveBookmark(BrowserBookmarkDto? bookmark)
    {
        if (bookmark is null)
        {
            return;
        }

        _bookmarks = BrowserDataLogic.RemoveBookmark(_bookmarks, bookmark.Url);
        PersistBookmarks();
        SyncBookmarks();
        RefreshBookmarkState();
    }

    [RelayCommand]
    private void ClearHistory()
    {
        _history = BrowserDataLogic.ClearHistory();
        PersistHistory();
        SyncHistory();
        StatusText = "История очищена.";
    }

    [RelayCommand]
    private void ToggleSidePane() => IsSidePaneOpen = !IsSidePaneOpen;

    /// <summary>
    /// Страница закрывается: сбрасываем вкладки к одной пустой. Иначе при
    /// повторном открытии браузера остаются вкладки прошлой сессии, каждая
    /// из которых при следующем показе снова начала бы грузить сеть.
    /// </summary>
    public void ResetForClose()
    {
        TabSet.Reset();
        Tabs.Clear();
        SyncTabs();
        AddressText = string.Empty;
        StatusText = string.Empty;
        IsLoading = false;
        LoadProgress = 0;
    }

    /// <summary>Обновляет состояние кнопок из модели вкладки.</summary>
    public void RefreshNavigationState()
    {
        CanGoBack = ActiveTab.CanGoBack;
        CanGoForward = ActiveTab.CanGoForward;
        RefreshBookmarkState();
        SyncTabs();
    }

    private void RefreshBookmarkState()
    {
        IsBookmarked = BrowserDataLogic.HasBookmark(_bookmarks, ActiveTab.Url);
        BookmarkButtonText = IsBookmarked ? "В закладках" : "В закладки";
    }

    private void SyncTabs()
    {
        // Точечная синхронизация вместо Clear/Add: полная пересборка коллекции
        // пересоздавала визуальное дерево вкладок на КАЖДУЮ навигацию —
        // отсюда подтормаживания и мигание полосы вкладок.
        var desired = TabSet.Tabs.ToList();

        // Удаляем элементы, которых больше нет (с конца — безопасно для индексов).
        for (var i = Tabs.Count - 1; i >= 0; i--)
        {
            if (!desired.Any(t => t.Id == Tabs[i].Id))
            {
                Tabs.RemoveAt(i);
            }
        }

        // Добавляем новые и обновляем существующие по порядку.
        for (var i = 0; i < desired.Count; i++)
        {
            var state = desired[i];
            var existing = Tabs.FirstOrDefault(t => t.Id == state.Id);

            if (existing is null)
            {
                Tabs.Insert(Math.Min(i, Tabs.Count), new BrowserTabItem(state));
            }
            else
            {
                existing.Title = state.DisplayTitle;
            }
        }

        // Активная вкладка — единственная с полной непрозрачностью.
        foreach (var tab in Tabs)
        {
            tab.IsActive = string.Equals(
                tab.State.Id, TabSet.Active.Id, StringComparison.Ordinal);
        }

        OnPropertyChanged(nameof(ActiveTab));
    }

    private void SyncBookmarks()
    {
        Bookmarks.Clear();
        foreach (var bookmark in _bookmarks)
        {
            Bookmarks.Add(bookmark);
        }
    }

    private void SyncHistory()
    {
        History.Clear();
        foreach (var entry in _history.AsEnumerable().Reverse())
        {
            History.Add(entry);
        }
    }

    private void PersistBookmarks()
    {
        try
        {
            BrowserBookmarksStore.Save(_bookmarksPath, _bookmarks);
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось сохранить закладки: {ex.Message}";
        }
    }

    private void PersistHistory()
    {
        try
        {
            BrowserHistoryStore.Save(_historyPath, _history);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Browser] history save failed: {ex.Message}");
        }
    }
}

/// <summary>Команда навигации, которую выполняет WebView2-контрол.</summary>
public enum BrowserCommand
{
    Back,
    Forward,
    Refresh,
    Stop,
}
