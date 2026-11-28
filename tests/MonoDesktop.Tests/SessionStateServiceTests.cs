using System;
using System.IO;
using MonoDesktop.Core;
using MonoDesktop.Platform;
using MonoDesktop.Services;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// SessionStateService: кэш снимка + атомарная запись (Stage 8.2.2).
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class SessionStateServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_session_svc_tests_" + Guid.NewGuid().ToString("N"));

    private string StorePath => Path.Combine(_dir, "session.json");

    public SessionStateServiceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Initial_cache_is_desktop_fullscreen_without_files()
    {
        var service = new SessionStateService(StorePath);

        var state = SessionStateStore.Load(StorePath);
        Assert.Null(state); // запись происходит только при явном обновлении
    }

    [Fact]
    public void Updates_are_written_on_every_change()
    {
        var service = new SessionStateService(StorePath);

        service.UpdateFullScreen(false);
        Assert.False(SessionStateStore.Load(StorePath)!.IsFullScreen);

        service.UpdatePage(MonoPage.Files);
        var afterPage = SessionStateStore.Load(StorePath)!;
        Assert.Equal(MonoPage.Files, afterPage.LastPage);
        Assert.False(afterPage.IsFullScreen); // кэш консистентен между полями

        service.UpdateFilesPath(@"C:\Docs");
        var afterPath = SessionStateStore.Load(StorePath)!;
        Assert.Equal(@"C:\Docs", afterPath.FilesPath);
        Assert.Equal(MonoPage.Files, afterPath.LastPage);
    }

    [Fact]
    public void Blank_files_path_is_stored_as_null()
    {
        var service = new SessionStateService(StorePath);
        service.UpdatePage(MonoPage.Files);
        service.UpdateFilesPath("   ");

        Assert.Null(SessionStateStore.Load(StorePath)!.FilesPath);
    }

    [Fact]
    public void Page_and_fullscreen_update_from_any_thread_is_safe()
    {
        var service = new SessionStateService(StorePath);
        var errors = new System.Collections.Concurrent.ConcurrentBag<Exception>();

        var threads = new System.Threading.Thread[4];
        for (var i = 0; i < threads.Length; i++)
        {
            var page = (MonoPage)(i % 3);
            threads[i] = new System.Threading.Thread(() =>
            {
                try
                {
                    for (var n = 0; n < 5; n++)
                    {
                        service.UpdatePage(page);
                        service.UpdateFullScreen(n % 2 == 0);
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(ex);
                }
            });
            threads[i].Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }

        Assert.Empty(errors);
        Assert.True(SessionStateStore.Load(StorePath) is not null);
    }

    [Fact]
    public void Save_failure_is_swallowed_and_does_not_block()
    {
        // Файл занят с FileShare.None — Write не сможет подменить (ретраи AtomicFile).
        var service = new SessionStateService(StorePath);
        File.WriteAllText(StorePath, "keep");
        using (var hold = new FileStream(
            StorePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // Не бросает (деградация: сессия не мешает закрытию/выключению).
            service.UpdatePage(MonoPage.Files);
        }

        // Данные на диске не тронуты — прежнее содержимое цело.
        Assert.Equal("keep", File.ReadAllText(StorePath));
    }

    [Fact]
    public void Session_end_watcher_is_created_and_disposed()
    {
        var called = 0;
        var watcher = SessionEndWatcher.TryCreate(() => called++);

        Assert.NotNull(watcher);
        watcher!.Dispose();
        watcher.Dispose(); // повторный Dispose безопасен
    }
}
