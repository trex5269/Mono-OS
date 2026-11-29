using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>Как трактовать ввод в адресной строке.</summary>
public enum BrowserInputKind
{
    /// <summary>Пустой ввод — ничего не делаем.</summary>
    Empty,

    /// <summary>Похоже на адрес — открываем как URL.</summary>
    Url,

    /// <summary>Похоже на запрос — ищем в поисковике.</summary>
    Search,
}

/// <summary>Разобранный ввод адресной строки.</summary>
/// <param name="Kind">URL или поиск.</param>
/// <param name="Uri">Итоговый адрес для навигации (null для Empty).</param>
public sealed record BrowserTarget(BrowserInputKind Kind, Uri? Uri);

/// <summary>
/// Адресная логика Mono Browser (Stage 9.4): отличает URL от поискового
/// запроса, чинит очевидные опечатки (пробелы, отсутствующая схема),
/// не выдумывает адреса для явных запросов. Без UI — полностью тестируемая.
/// </summary>
public static class BrowserAddress
{
    /// <summary>Поисковик по умолчанию (DuckDuckGo: без трекинга, работает без ключей).</summary>
    public const string SearchEngineUrl = "https://duckduckgo.com/?q=";

    /// <summary>Домашняя страница Mono Browser.</summary>
    public const string HomeUrl = "https://duckduckgo.com/";

    /// <summary>
    /// Разбирает ввод. Правила:
    /// 1. Пустое → Empty.
    /// 2. Явная схема http/https/file/about → Url как есть.
    /// 3. Похоже на домен (точка + известный TLD, localhost, IP) → https://.
    /// 4. Иначе → поиск.
    /// </summary>
    public static BrowserTarget Resolve(string? input)
    {
        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return new BrowserTarget(BrowserInputKind.Empty, null);
        }

        // Явная схема — доверяем как есть (кроме javascript/data: их не пускаем
        // из адресной строки: это путь к выполнению чужого кода/подмене страницы).
        if (Uri.TryCreate(text, UriKind.Absolute, out var explicitUri)
            && (explicitUri.Scheme is "http" or "https" or "file" or "about"))
        {
            return new BrowserTarget(BrowserInputKind.Url, explicitUri);
        }

        var candidate = text.Replace(' ', '\0').Replace("\0", "%20");

        // localhost / IP / домен с точкой → https (или http для localhost).
        if (LooksLikeHost(candidate))
        {
            var scheme = IsLocalHost(candidate) ? "http" : "https";
            if (Uri.TryCreate($"{scheme}://{candidate}", UriKind.Absolute, out var webUri))
            {
                return new BrowserTarget(BrowserInputKind.Url, webUri);
            }
        }

        var query = Uri.EscapeDataString(text);
        return new BrowserTarget(
            BrowserInputKind.Search,
            new Uri(SearchEngineUrl + query, UriKind.Absolute));
    }

    /// <summary>Адрес для поиска по строке (для контекстного меню «искать»).</summary>
    public static Uri SearchUri(string query)
        => new(SearchEngineUrl + Uri.EscapeDataString(query?.Trim() ?? string.Empty), UriKind.Absolute);

    /// <summary>
    /// Похоже ли на хост: localhost, IPv4, домен с точкой и TLD ≥ 2 букв.
    /// Путь/порт допускаются — «example.com/page» остаётся адресом, а не поиском.
    /// </summary>
    private static bool LooksLikeHost(string text)
    {
        if (text.Length == 0 || text.Contains('\\') || text.Contains(' '))
        {
            return false;
        }

        // Отделяем путь/запрос и порт — проверяем только хост.
        var authority = text.Split('/')[0];
        var hostPart = authority.Contains('@')
            ? authority[(authority.LastIndexOf('@') + 1)..]
            : authority;

        if (IsLocalHost(hostPart) || System.Net.IPAddress.TryParse(hostPart.Split(':')[0], out _))
        {
            return true;
        }

        var host = hostPart.Split(':')[0];
        if (host.Length < 4 || !host.Contains('.'))
        {
            return false;
        }

        var labels = host.Split('.');
        var tld = labels[^1];
        return tld.Length >= 2
               && tld.All(char.IsLetter)
               && labels.All(l => l.Length > 0)
               && !host.EndsWith('.');
    }

    private static bool IsLocalHost(string text)
    {
        var host = text.Split(':')[0];
        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
               || host.StartsWith("127.", StringComparison.Ordinal)
               || host == "::1"
               || host == "[::1]";
    }

    /// <summary>
    /// Отображаемый адрес: убирает «https://» и хвостовой «/» для читаемости,
    /// но оставляет схему для file/about (иначе адрес теряет смысл).
    /// </summary>
    public static string ToDisplayString(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return url;
        }

        if (uri.Scheme is not ("http" or "https"))
        {
            return url;
        }

        // Текст из Uri теряет исходное кодирование, но и не «съедает» пробелы:
        // пробелы в URI и так закодированы как %20.
        var path = uri.PathAndQuery;
        if (path == "/" && uri.Fragment.Length == 0)
        {
            return uri.Host;
        }

        if (path.Length > 1 && path.EndsWith('/') && uri.Fragment.Length == 0)
        {
            path = path[..^1];
        }

        return uri.Host + path + uri.Fragment;
    }
}

/// <summary>Закладка Mono Browser.</summary>
public sealed class BrowserBookmarkDto
{
    public BrowserBookmarkDto()
    {
    }

    public BrowserBookmarkDto(string title, string url, string createdUtc)
    {
        Title = title;
        Url = url;
        CreatedUtc = createdUtc;
    }

    public string Title { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string CreatedUtc { get; set; } = string.Empty;
}

/// <summary>Запись истории посещений.</summary>
public sealed class BrowserHistoryEntry
{
    public BrowserHistoryEntry()
    {
    }

    public BrowserHistoryEntry(string title, string url, string visitedUtc)
    {
        Title = title;
        Url = url;
        VisitedUtc = visitedUtc;
    }

    public string Title { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string VisitedUtc { get; set; } = string.Empty;

    /// <summary>Время для UI: «dd.MM HH:mm» (локальное). Не сериализуется.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string VisitedText
    {
        get
        {
            if (!DateTime.TryParse(VisitedUtc, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var utc))
            {
                return string.Empty;
            }

            return utc.ToLocalTime().ToString("dd.MM HH:mm");
        }
    }

    /// <summary>Короткий адрес для списка. Не сериализуется.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string DisplayUrl => BrowserAddress.ToDisplayString(Url);
}

/// <summary>
/// Логика закладок и истории (без UI): добавление без дублей, удаление,
/// ограничение истории, дедупликация подряд идущих одинаковых адресов.
/// </summary>
public static class BrowserDataLogic
{
    /// <summary>Сколько последних посещений храним.</summary>
    public const int MaxHistory = 300;

    /// <summary>Добавляет закладку; повторный URL обновляет заголовок, а не дублирует.</summary>
    public static List<BrowserBookmarkDto> AddBookmark(
        IReadOnlyList<BrowserBookmarkDto> bookmarks, string title, string url, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(bookmarks);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var normalized = NormalizeUrl(url);
        var result = new List<BrowserBookmarkDto>(bookmarks.Count + 1);
        var replaced = false;

        foreach (var bookmark in bookmarks)
        {
            if (NormalizeUrl(bookmark.Url) == normalized)
            {
                result.Add(new BrowserBookmarkDto(
                    string.IsNullOrWhiteSpace(title) ? bookmark.Title : title,
                    url,
                    bookmark.CreatedUtc));
                replaced = true;
            }
            else
            {
                result.Add(bookmark);
            }
        }

        if (!replaced)
        {
            result.Add(new BrowserBookmarkDto(
                string.IsNullOrWhiteSpace(title) ? url : title,
                url,
                utcNow.ToString("O")));
        }

        return result;
    }

    public static List<BrowserBookmarkDto> RemoveBookmark(
        IReadOnlyList<BrowserBookmarkDto> bookmarks, string url)
    {
        ArgumentNullException.ThrowIfNull(bookmarks);
        var normalized = NormalizeUrl(url);
        return bookmarks.Where(b => NormalizeUrl(b.Url) != normalized).ToList();
    }

    public static bool HasBookmark(IReadOnlyList<BrowserBookmarkDto> bookmarks, string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || bookmarks.Count == 0)
        {
            return false;
        }

        var normalized = NormalizeUrl(url);
        return bookmarks.Any(b => NormalizeUrl(b.Url) == normalized);
    }

    /// <summary>
    /// Добавляет посещение: подряд идущий тот же адрес не дублируется
    /// (обновляется время), история обрезается до лимита.
    /// </summary>
    public static List<BrowserHistoryEntry> AddHistory(
        IReadOnlyList<BrowserHistoryEntry> history, string title, string url, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var stamp = utcNow.ToString("O");
        var result = new List<BrowserHistoryEntry>(history);

        if (result.Count > 0
            && NormalizeUrl(result[^1].Url) == NormalizeUrl(url))
        {
            result[^1] = new BrowserHistoryEntry(
                string.IsNullOrWhiteSpace(title) ? result[^1].Title : title, url, stamp);
        }
        else
        {
            result.Add(new BrowserHistoryEntry(
                string.IsNullOrWhiteSpace(title) ? url : title, url, stamp));
        }

        if (result.Count > MaxHistory)
        {
            result.RemoveRange(0, result.Count - MaxHistory);
        }

        return result;
    }

    public static List<BrowserHistoryEntry> ClearHistory() => new();

    /// <summary>Нормализация URL для сравнения: без хвостового «/» и регистра схемы/хоста.</summary>
    public static string NormalizeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        var text = url.Trim();
        if (Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            var path = uri.PathAndQuery.TrimEnd('/');
            return (uri.Scheme + "://" + uri.Host + path + uri.Fragment).ToLowerInvariant();
        }

        return text.TrimEnd('/').ToLowerInvariant();
    }
}

/// <summary>Хранилища браузера: закладки и история (атомарно, версионно).</summary>
public static class BrowserBookmarksStore
{
    public static List<BrowserBookmarkDto> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<BrowserBookmarkDto>>(path).Value
               ?? new List<BrowserBookmarkDto>();
    }

    public static void Save(string path, IReadOnlyList<BrowserBookmarkDto> bookmarks)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bookmarks);
        VersionedFile.Write(path, bookmarks);
    }
}

public static class BrowserHistoryStore
{
    public static List<BrowserHistoryEntry> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<BrowserHistoryEntry>>(path).Value
               ?? new List<BrowserHistoryEntry>();
    }

    public static void Save(string path, IReadOnlyList<BrowserHistoryEntry> history)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(history);
        VersionedFile.Write(path, history);
    }
}

/// <summary>
/// Состояние вкладки (без UI): адрес, заголовок, стек переходов.
/// WebView2-контрол живёт в странице и подписан на это состояние.
/// </summary>
public sealed class BrowserTabState
{
    public BrowserTabState(string? initialUrl = null)
    {
        if (!string.IsNullOrWhiteSpace(initialUrl))
        {
            Stack.Push(initialUrl);
        }
    }

    /// <summary>Стабильный Id вкладки (для сопоставления с контролом).</summary>
    public string Id { get; } = Guid.NewGuid().ToString("N");

    /// <summary>Текущий адрес.</summary>
    public string? Url => Stack.Current;

    /// <summary>Заголовок страницы (после навигации).</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Стек назад/вперёд.</summary>
    public BrowserHistoryStack Stack { get; } = new();

    /// <summary>Текст для ярлыка вкладки.</summary>
    public string DisplayTitle
        => string.IsNullOrWhiteSpace(Title)
            ? (string.IsNullOrWhiteSpace(Url) ? "Новая вкладка" : BrowserAddress.ToDisplayString(Url))
            : Title;

    public bool CanGoBack => Stack.CanGoBack;

    public bool CanGoForward => Stack.CanGoForward;

    /// <summary>Записывает переход и обновляет URL.</summary>
    public void Navigate(string url)
    {
        Stack.Push(url);
        Title = string.Empty;
    }
}

/// <summary>
/// Набор вкладок (без UI): открытие, закрытие, выбор активной.
/// Гарантии: всегда есть хотя бы одна вкладка; активный индекс всегда валиден.
/// </summary>
public sealed class BrowserTabSet
{
    private readonly List<BrowserTabState> _tabs = new();
    private int _activeIndex = -1;

    public BrowserTabSet()
    {
        AddTab(); // стартовая вкладка
    }

    public IReadOnlyList<BrowserTabState> Tabs => _tabs;

    public int ActiveIndex => _activeIndex;

    public BrowserTabState Active
    {
        get
        {
            if (_activeIndex < 0 || _activeIndex >= _tabs.Count)
            {
                _activeIndex = Math.Max(0, _tabs.Count - 1);
            }

            return _tabs[_activeIndex];
        }
    }

    /// <summary>Открывает новую вкладку справа и делает её активной.</summary>
    public BrowserTabState AddTab(string? url = null)
    {
        var tab = new BrowserTabState(url);
        _tabs.Add(tab);
        _activeIndex = _tabs.Count - 1;
        return tab;
    }

    /// <summary>Закрывает вкладку; активной становится соседняя.</summary>
    public void CloseTab(BrowserTabState tab)
    {
        ArgumentNullException.ThrowIfNull(tab);

        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        _tabs.RemoveAt(index);

        if (_tabs.Count == 0)
        {
            AddTab(); // последняя вкладка не закрывается — открывается новая
            return;
        }

        if (_activeIndex > index)
        {
            _activeIndex--;
        }
        else if (_activeIndex == index)
        {
            _activeIndex = Math.Min(index, _tabs.Count - 1);
        }
    }

    public void Activate(BrowserTabState tab)
    {
        var index = _tabs.IndexOf(tab);
        if (index >= 0)
        {
            _activeIndex = index;
        }
    }

    /// <summary>Закрывает текущую вкладку.</summary>
    public void CloseActive() => CloseTab(Active);

    /// <summary>
    /// Сброс к одной пустой вкладке (закрытие браузера). Стек переходов
    /// каждой вкладки очищается: возврат «назад» в закрытую сессию не нужен.
    /// </summary>
    public void Reset()
    {
        _tabs.Clear();
        _activeIndex = -1;
        AddTab();
    }
}

/// <summary>
/// Стек навигации вкладки (назад/вперёд) с классической семантикой браузера:
/// новый переход обрезает «вперёд», назад/вперёд не создают новых записей.
/// </summary>
public sealed class BrowserHistoryStack
{
    private readonly List<string> _entries = new();
    private int _index = -1;

    /// <summary>Текущий адрес (null — переходов ещё не было).</summary>
    public string? Current => _index >= 0 && _index < _entries.Count ? _entries[_index] : null;

    public bool CanGoBack => _index > 0;

    public bool CanGoForward => _index >= 0 && _index < _entries.Count - 1;

    /// <summary>Записывает переход. Повтор текущего адреса — без изменений.</summary>
    public void Push(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        if (Current is not null
            && BrowserDataLogic.NormalizeUrl(Current) == BrowserDataLogic.NormalizeUrl(url))
        {
            return;
        }

        if (CanGoForward)
        {
            _entries.RemoveRange(_index + 1, _entries.Count - _index - 1);
        }

        _entries.Add(url);
        _index = _entries.Count - 1;
    }

    public string? GoBack()
    {
        if (!CanGoBack)
        {
            return null;
        }

        _index--;
        return Current;
    }

    public string? GoForward()
    {
        if (!CanGoForward)
        {
            return null;
        }

        _index++;
        return Current;
    }

    /// <summary>Сброс стека (новая вкладка).</summary>
    public void Clear()
    {
        _entries.Clear();
        _index = -1;
    }
}
