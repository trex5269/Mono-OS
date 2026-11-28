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

    // ================== Восстановление (Stage 8.2.3) ==================

    [Fact]
    public void LoadRestored_without_file_defaults_to_desktop_fullscreen()
    {
        var service = new SessionStateService(StorePath);

        var restored = service.LoadRestored();

        Assert.Equal(MonoPage.Desktop, restored.Page);
        Assert.Null(restored.FilesPath);
        Assert.Null(service.PendingFilesStartPath);
        Assert.True(restored.IsFullScreen);
    }

    [Fact]
    public void LoadRestored_files_page_with_existing_dir_restores_path()
    {
        var existingDir = Path.Combine(_dir, "docs");
        Directory.CreateDirectory(existingDir);
        SessionStateStore.Save(StorePath, new SessionStateDto(
            MonoPage.Files, existingDir, IsFullScreen: false, SavedUtc: "now"));

        var service = new SessionStateService(StorePath);
        var restored = service.LoadRestored();

        Assert.Equal(MonoPage.Files, restored.Page);
        Assert.Equal(existingDir, restored.FilesPath);
        Assert.Equal(existingDir, service.PendingFilesStartPath); // приоритет над настройками
        Assert.False(restored.IsFullScreen);
    }

    [Fact]
    public void LoadRestored_missing_dir_falls_back_to_settings_folder()
    {
        SessionStateStore.Save(StorePath, new SessionStateDto(
            MonoPage.Files, @"C:\mono-no-such-dir-42", IsFullScreen: true, SavedUtc: "now"));

        var service = new SessionStateService(StorePath);
        var restored = service.LoadRestored();

        // Страница Files сохранена, но папка недоступна → настройки (FilesPath=null).
        Assert.Equal(MonoPage.Files, restored.Page);
        Assert.Null(restored.FilesPath);
        Assert.Null(service.PendingFilesStartPath);
    }

    [Fact]
    public void LoadRestored_drives_pseudo_path_is_restored()
    {
        SessionStateStore.Save(StorePath, new SessionStateDto(
            MonoPage.Files, "::{Drives}", IsFullScreen: true, SavedUtc: "now"));

        var service = new SessionStateService(StorePath);
        var restored = service.LoadRestored();

        Assert.Equal("::{Drives}", restored.FilesPath);
        Assert.Equal("::{Drives}", service.PendingFilesStartPath);
    }

    [Fact]
    public void LoadRestored_desktop_session_does_not_override_files_folder()
    {
        var existingDir = Path.Combine(_dir, "stale");
        Directory.CreateDirectory(existingDir);
        SessionStateStore.Save(StorePath, new SessionStateDto(
            MonoPage.Desktop, existingDir, IsFullScreen: false, SavedUtc: "now"));

        var service = new SessionStateService(StorePath);
        var restored = service.LoadRestored();

        Assert.Equal(MonoPage.Desktop, restored.Page);
        Assert.Null(restored.FilesPath);
        Assert.Null(service.PendingFilesStartPath);
    }

    [Fact]
    public void LoadRestored_corrupt_file_falls_back_to_defaults_without_throwing()
    {
        File.WriteAllText(StorePath, "{broken");

        var service = new SessionStateService(StorePath);
        var restored = service.LoadRestored();

        Assert.Equal(MonoPage.Desktop, restored.Page);
        Assert.Null(service.PendingFilesStartPath);
        Assert.True(restored.IsFullScreen);
    }

    // ================== «Начать заново» / Safe Mode: read-only (8.3.4) ==================

    [Fact]
    public void ClearPendingFilesStartPath_does_not_touch_files()
    {
        var existingDir = Path.Combine(_dir, "docs");
        Directory.CreateDirectory(existingDir);
        SessionStateStore.Save(StorePath, new SessionStateDto(
            MonoPage.Files, existingDir, IsFullScreen: false, SavedUtc: "now"));

        var service = new SessionStateService(StorePath);
        service.LoadRestored();
        Assert.Equal(existingDir, service.PendingFilesStartPath);

        var before = File.ReadAllBytes(StorePath);
        var beforeBak = File.Exists(StorePath + ".bak")
            ? File.ReadAllBytes(StorePath + ".bak") : null;

        // Аналог выбора «Начать заново»: очистка pending — только память.
        service.ClearPendingFilesStartPath();

        Assert.Null(service.PendingFilesStartPath);

        // session.json байт-в-байт не изменён и не удалён.
        Assert.True(File.Exists(StorePath));
        Assert.Equal(before, File.ReadAllBytes(StorePath));
        if (beforeBak is not null)
        {
            Assert.Equal(beforeBak, File.ReadAllBytes(StorePath + ".bak"));
        }
    }

    [Fact]
    public void Settings_and_pinned_stores_are_untouched_by_decline_flow()
    {
        var settingsPath = Path.Combine(_dir, "settings.json");
        var pinnedPath = Path.Combine(_dir, "pinned.json");
        SettingsStore.Save(settingsPath, new SettingsDto(@"C:\Docs"));
        PinnedAppsStore.Save(pinnedPath,
            new System.Collections.Generic.List<PinnedAppDto>
            {
                new(@"C:\a.exe", "A", "a"),
            });

        var settingsBefore = File.ReadAllBytes(settingsPath);
        var pinnedBefore = File.ReadAllBytes(pinnedPath);

        // Полный сценарий отказа/безопасного режима (без UI): чтение + отказ.
        var service = new SessionStateService(StorePath);
        service.LoadRestored();
        service.ClearPendingFilesStartPath();

        Assert.Equal(settingsBefore, File.ReadAllBytes(settingsPath));
        Assert.Equal(pinnedBefore, File.ReadAllBytes(pinnedPath));
    }
}
