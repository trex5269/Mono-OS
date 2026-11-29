using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>Mono Browser: адресная логика, закладки, история, стек навигации (Stage 9.4).</summary>
public sealed class BrowserTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono-browser-tests-" + Guid.NewGuid().ToString("N"));

    public BrowserTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch
        {
            // Временная папка.
        }
    }

    // ================== Адресная строка ==================

    [Theory]
    [InlineData("https://example.com/page", "https://example.com/page")]
    [InlineData("http://example.com", "http://example.com/")]
    [InlineData("  https://example.com  ", "https://example.com/")]
    [InlineData("file:///C:/Windows", "file:///C:/Windows")]
    public void Explicit_scheme_is_used_as_is(string input, string expected)
    {
        var target = BrowserAddress.Resolve(input);

        Assert.Equal(BrowserInputKind.Url, target.Kind);
        Assert.Equal(expected, target.Uri!.ToString());
    }

    [Theory]
    [InlineData("example.com", "example.com")]
    [InlineData("www.example.com/path?q=1", "www.example.com")]
    [InlineData("sub.domain.co.uk", "sub.domain.co.uk")]
    public void Domain_like_input_gets_https(string input, string expectedHost)
    {
        var target = BrowserAddress.Resolve(input);

        Assert.Equal(BrowserInputKind.Url, target.Kind);
        Assert.Equal("https", target.Uri!.Scheme);
        Assert.Equal(expectedHost, target.Uri.Host);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("localhost:3000")]
    [InlineData("127.0.0.1")]
    public void Local_addresses_get_http(string input)
    {
        var target = BrowserAddress.Resolve(input);

        Assert.Equal(BrowserInputKind.Url, target.Kind);
        Assert.Equal("http", target.Uri!.Scheme);
    }

    [Theory]
    [InlineData("котики видео")]
    [InlineData("how to cook pasta")]
    [InlineData("цена биткоина сегодня")]
    [InlineData("C# tutorial")]
    public void Plain_text_becomes_search(string input)
    {
        var target = BrowserAddress.Resolve(input);

        Assert.Equal(BrowserInputKind.Search, target.Kind);
        Assert.StartsWith(BrowserAddress.SearchEngineUrl, target.Uri!.ToString());
    }

    [Fact]
    public void Search_query_is_encoded()
    {
        var target = BrowserAddress.Resolve("котики & собачки");

        Assert.Equal(BrowserInputKind.Search, target.Kind);

        // AbsoluteUri сохраняет процентное кодирование (ToString его раскрывает).
        var uri = target.Uri!.AbsoluteUri;
        Assert.DoesNotContain(" ", uri);
        Assert.Contains("%26", uri);            // «&» закодирован
        Assert.Contains("%D0%BA", uri);         // кириллица закодирована
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_input_is_empty(string? input)
        => Assert.Equal(BrowserInputKind.Empty, BrowserAddress.Resolve(input).Kind);

    /// <summary>javascript:/data: не должны исполняться из адресной строки.</summary>
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    public void Dangerous_schemes_are_not_navigated(string input)
    {
        var target = BrowserAddress.Resolve(input);

        Assert.NotEqual(BrowserInputKind.Url, target.Kind);
    }

    [Theory]
    [InlineData("https://example.com/", "example.com")]
    [InlineData("https://example.com/page", "example.com/page")]
    [InlineData("https://example.com/page/", "example.com/page")]
    public void Display_string_is_readable(string url, string expected)
        => Assert.Equal(expected, BrowserAddress.ToDisplayString(url));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Display_string_handles_empty(string? url)
        => Assert.Equal(string.Empty, BrowserAddress.ToDisplayString(url));

    // ================== Закладки ==================

    [Fact]
    public void AddBookmark_appends_new_bookmark()
    {
        var result = BrowserDataLogic.AddBookmark(
            new List<BrowserBookmarkDto>(), "Example", "https://example.com/", DateTime.UtcNow);

        Assert.Single(result);
        Assert.Equal("Example", result[0].Title);
    }

    [Fact]
    public void AddBookmark_does_not_duplicate_same_url()
    {
        var now = DateTime.UtcNow;
        var bookmarks = BrowserDataLogic.AddBookmark(
            new List<BrowserBookmarkDto>(), "Старое имя", "https://example.com", now);

        var updated = BrowserDataLogic.AddBookmark(bookmarks, "Новое имя", "https://example.com/", now);

        Assert.Single(updated);
        Assert.Equal("Новое имя", updated[0].Title);
        Assert.Equal(bookmarks[0].CreatedUtc, updated[0].CreatedUtc);
    }

    [Fact]
    public void RemoveBookmark_drops_only_matching_url()
    {
        var now = DateTime.UtcNow;
        var bookmarks = BrowserDataLogic.AddBookmark(
            new List<BrowserBookmarkDto>(), "A", "https://a.example", now);
        bookmarks = BrowserDataLogic.AddBookmark(bookmarks, "B", "https://b.example", now);

        var result = BrowserDataLogic.RemoveBookmark(bookmarks, "https://a.example/");

        Assert.Single(result);
        Assert.Equal("B", result[0].Title);
    }

    [Fact]
    public void HasBookmark_ignores_trailing_slash_and_case()
    {
        var bookmarks = new List<BrowserBookmarkDto>
        {
            new("X", "https://Example.com/Page", DateTime.UtcNow.ToString("O")),
        };

        Assert.True(BrowserDataLogic.HasBookmark(bookmarks, "https://example.com/Page/"));
        Assert.False(BrowserDataLogic.HasBookmark(bookmarks, "https://example.com/Other"));
        Assert.False(BrowserDataLogic.HasBookmark(bookmarks, null));
    }

    // ================== История ==================

    [Fact]
    public void History_adds_visits_and_skips_consecutive_duplicate()
    {
        var now = DateTime.UtcNow;
        var history = BrowserDataLogic.AddHistory(
            new List<BrowserHistoryEntry>(), "A", "https://a.example", now);

        history = BrowserDataLogic.AddHistory(history, "A", "https://a.example/", now.AddSeconds(5));

        Assert.Single(history);
        Assert.NotEqual(history[0].VisitedUtc, now.ToString("O")); // время обновилось
    }

    [Fact]
    public void History_keeps_different_visits()
    {
        var now = DateTime.UtcNow;
        var history = BrowserDataLogic.AddHistory(
            new List<BrowserHistoryEntry>(), "A", "https://a.example", now);
        history = BrowserDataLogic.AddHistory(history, "B", "https://b.example", now);

        Assert.Equal(2, history.Count);
    }

    [Fact]
    public void History_is_trimmed_to_limit()
    {
        var history = new List<BrowserHistoryEntry>();
        for (var i = 0; i < BrowserDataLogic.MaxHistory + 20; i++)
        {
            history = BrowserDataLogic.AddHistory(
                history, $"Page {i}", $"https://example.com/{i}", DateTime.UtcNow);
        }

        Assert.Equal(BrowserDataLogic.MaxHistory, history.Count);
        Assert.EndsWith($"/{BrowserDataLogic.MaxHistory + 19}", history[^1].Url);
    }

    [Fact]
    public void History_entries_have_readable_time()
    {
        var entry = new BrowserHistoryEntry("T", "https://example.com", "2026-05-04T10:00:00.0000000Z");
        Assert.False(string.IsNullOrWhiteSpace(entry.VisitedText));
        Assert.Equal("example.com", entry.DisplayUrl);
    }

    /// <summary>
    /// Вычисляемые поля не должны попадать в файл: иначе они навсегда
    /// сохраняются устаревшими и раздувают хранилище.
    /// </summary>
    [Fact]
    public void History_file_contains_only_stored_fields()
    {
        var path = Path.Combine(_dir, "history-shape.json");
        BrowserHistoryStore.Save(path, new List<BrowserHistoryEntry>
        {
            new("Заголовок", "https://example.com", "2026-05-04T10:00:00.0000000Z"),
        });

        var json = File.ReadAllText(path);
        Assert.Contains("\"visitedUtc\"", json);
        Assert.DoesNotContain("visitedText", json);
        Assert.DoesNotContain("displayUrl", json);
    }

    /// <summary>
    /// Регрессия: Navigate() сбрасывает заголовок, поэтому при завершении
    /// навигации титул присваивается после — в историю идёт название, не URL.
    /// </summary>
    [Fact]
    public void Completed_navigation_records_page_title_not_url()
    {
        var bookmarksPath = Path.Combine(_dir, "bm.json");
        var historyPath = Path.Combine(_dir, "hist.json");
        var vm = new MonoDesktop.MonoFiles.ViewModels.BrowserViewModel(
            bookmarksPath, historyPath, () => DateTime.UtcNow);

        vm.NavigateTo("https://example.com");
        vm.ReportNavigationCompleted("https://example.com", "Example Domain", true, null);

        Assert.Equal("Example Domain", vm.ActiveTab.Title);
        Assert.Equal("Example Domain", vm.History[0].Title);
    }

    /// <summary>Неуспешная навигация не попадает в историю.</summary>
    [Fact]
    public void Failed_navigation_is_not_stored_in_history()
    {
        var vm = new MonoDesktop.MonoFiles.ViewModels.BrowserViewModel(
            Path.Combine(_dir, "bm2.json"), Path.Combine(_dir, "hist2.json"), () => DateTime.UtcNow);

        vm.NavigateTo("https://nonexistent.example");
        vm.ReportNavigationCompleted(
            "https://nonexistent.example", null, false, "Не удалось найти сервер.");

        Assert.Empty(vm.History);
        Assert.Contains("Не удалось загрузить", vm.StatusText);
    }

    [Fact]
    public void Bookmark_toggle_adds_then_removes()
    {
        var vm = new MonoDesktop.MonoFiles.ViewModels.BrowserViewModel(
            Path.Combine(_dir, "bm3.json"), Path.Combine(_dir, "hist3.json"), () => DateTime.UtcNow);

        vm.NavigateTo("https://example.com");
        vm.RefreshNavigationState();

        vm.ToggleBookmarkCommand.Execute(null);
        Assert.True(vm.IsBookmarked);
        Assert.Single(vm.Bookmarks);

        vm.ToggleBookmarkCommand.Execute(null);
        Assert.False(vm.IsBookmarked);
        Assert.Empty(vm.Bookmarks);
    }

    // ================== Стек навигации ==================

    [Fact]
    public void Stack_supports_back_and_forward()
    {
        var stack = new BrowserHistoryStack();
        stack.Push("https://a.example");
        stack.Push("https://b.example");
        stack.Push("https://c.example");

        Assert.True(stack.CanGoBack);
        Assert.False(stack.CanGoForward);
        Assert.Equal("https://b.example", stack.GoBack());
        Assert.Equal("https://a.example", stack.GoBack());
        Assert.Null(stack.GoBack());
        Assert.Equal("https://b.example", stack.GoForward());
    }

    [Fact]
    public void Stack_drops_forward_entries_after_new_navigation()
    {
        var stack = new BrowserHistoryStack();
        stack.Push("https://a.example");
        stack.Push("https://b.example");
        stack.GoBack();
        stack.Push("https://c.example");

        Assert.False(stack.CanGoForward);
        Assert.Equal("https://c.example", stack.Current);
        Assert.Equal("https://a.example", stack.GoBack());
    }

    [Fact]
    public void Stack_ignores_repeated_same_url()
    {
        var stack = new BrowserHistoryStack();
        stack.Push("https://a.example");
        stack.Push("https://a.example/");

        Assert.False(stack.CanGoBack);
        Assert.Single(new[] { stack.Current });
    }

    [Fact]
    public void Stack_clear_resets_everything()
    {
        var stack = new BrowserHistoryStack();
        stack.Push("https://a.example");
        stack.Push("https://b.example");
        stack.Clear();

        Assert.Null(stack.Current);
        Assert.False(stack.CanGoBack);
        Assert.False(stack.CanGoForward);
    }

    // ================== Вкладки ==================

    [Fact]
    public void Tab_set_starts_with_one_tab()
    {
        var set = new BrowserTabSet();
        Assert.Single(set.Tabs);
        Assert.NotNull(set.Active);
    }

    [Fact]
    public void New_tab_becomes_active()
    {
        var set = new BrowserTabSet();
        var added = set.AddTab("https://example.com");

        Assert.Equal(2, set.Tabs.Count);
        Assert.Same(added, set.Active);
    }

    [Fact]
    public void Closing_active_tab_activates_neighbour()
    {
        var set = new BrowserTabSet();
        var second = set.AddTab("https://b.example");
        var third = set.AddTab("https://c.example");

        set.CloseTab(third);

        Assert.Equal(2, set.Tabs.Count);
        Assert.Contains(set.Active, set.Tabs);
        Assert.NotSame(third, set.Active);
    }

    [Fact]
    public void Closing_last_tab_opens_fresh_one()
    {
        var set = new BrowserTabSet();
        set.CloseTab(set.Active);

        // Последняя вкладка не закрывается «в никуда» — открывается новая.
        Assert.Single(set.Tabs);
        Assert.NotNull(set.Active);
    }

    /// <summary>Сброс при закрытии браузера: одна пустая вкладка, без истории.</summary>
    [Fact]
    public void Reset_leaves_single_empty_tab()
    {
        var set = new BrowserTabSet();
        set.AddTab("https://a.example");
        set.AddTab("https://b.example");

        set.Reset();

        Assert.Single(set.Tabs);
        Assert.Null(set.Active.Url);
        Assert.False(set.Active.CanGoBack);
        Assert.False(set.Active.CanGoForward);
    }

    /// <summary>Reset снимает состояние «запущено» — старые адреса не грузятся.</summary>
    [Fact]
    public void Reset_clears_navigation_stack_of_surviving_tab()
    {
        var set = new BrowserTabSet();
        set.Active.Navigate("https://example.com");
        set.Active.Navigate("https://example.com/page");

        set.Reset();

        Assert.Null(set.Active.Url);
        Assert.Equal(string.Empty, set.Active.Title);
    }

    // ================== Хранилища ==================

    [Fact]
    public void Bookmarks_roundtrip()
    {
        var path = Path.Combine(_dir, "bookmarks.json");
        var now = DateTime.UtcNow;
        var bookmarks = BrowserDataLogic.AddBookmark(
            new List<BrowserBookmarkDto>(), "Example", "https://example.com", now);

        BrowserBookmarksStore.Save(path, bookmarks);
        var loaded = BrowserBookmarksStore.Load(path);

        Assert.Single(loaded);
        Assert.Equal("https://example.com", loaded[0].Url);
    }

    [Fact]
    public void History_roundtrip()
    {
        var path = Path.Combine(_dir, "history.json");
        var history = BrowserDataLogic.AddHistory(
            new List<BrowserHistoryEntry>(), "Example", "https://example.com", DateTime.UtcNow);

        BrowserHistoryStore.Save(path, history);
        var loaded = BrowserHistoryStore.Load(path);

        Assert.Single(loaded);
        Assert.Equal("Example", loaded[0].Title);
    }

    [Fact]
    public void Stores_handle_missing_files()
    {
        Assert.Empty(BrowserBookmarksStore.Load(Path.Combine(_dir, "none.json")));
        Assert.Empty(BrowserHistoryStore.Load(Path.Combine(_dir, "none2.json")));
    }
}
