using System;
using System.IO;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// SessionStateStore: снимок сессии, валидация восстановления (Stage 8.2.1).
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class SessionStateStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_session_tests_" + Guid.NewGuid().ToString("N"));

    private string SessionPath => Path.Combine(_dir, "session.json");

    public SessionStateStoreTests() => Directory.CreateDirectory(_dir);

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

    // ================== Сохранение/чтение ==================

    [Fact]
    public void Save_load_roundtrip_keeps_envelope_and_fields()
    {
        var state = new SessionStateDto(MonoPage.Files, @"C:\Users\A\Docs",
            IsFullScreen: false, SavedUtc: "2026-11-28T20:00:00.0000000Z");

        SessionStateStore.Save(SessionPath, state);
        var loaded = SessionStateStore.Load(SessionPath);

        Assert.NotNull(loaded);
        Assert.Equal(MonoPage.Files, loaded!.LastPage);
        Assert.Equal(@"C:\Users\A\Docs", loaded.FilesPath);
        Assert.False(loaded.IsFullScreen);
        Assert.Equal("2026-11-28T20:00:00.0000000Z", loaded.SavedUtc);

        // Конверт v1 на диске.
        Assert.Contains("\"v\":", File.ReadAllText(SessionPath));
    }

    [Fact]
    public void Second_save_creates_bak_with_previous_state()
    {
        SessionStateStore.Save(SessionPath,
            new SessionStateDto(MonoPage.Desktop, null, true, "2026-11-28T20:00:01Z"));
        SessionStateStore.Save(SessionPath,
            new SessionStateDto(MonoPage.Files, @"C:\X", false, "2026-11-28T20:00:02Z"));

        Assert.True(File.Exists(SessionPath + ".bak"));
        Assert.Equal(MonoPage.Files, SessionStateStore.Load(SessionPath)!.LastPage);
    }

    [Fact]
    public void Missing_file_loads_null()
        => Assert.Null(SessionStateStore.Load(SessionPath));

    [Fact]
    public void Corrupt_file_loads_null_without_losing_bytes()
    {
        File.WriteAllText(SessionPath, "{broken json");
        VersionedFile.ResetHealings();

        Assert.Null(SessionStateStore.Load(SessionPath));

        // Политика 8.4.4: байты сохранены, ничего не перезаписано автоматически.
        Assert.Single(Directory.GetFiles(_dir, "session.json.corrupt-*"));
    }

    [Fact]
    public void Future_version_file_is_not_applied_and_not_overwritten()
    {
        var future = """{"v":77,"data":{"LastPage":0,"FilesPath":null,"IsFullScreen":true,"SavedUtc":"x"}}""";
        File.WriteAllText(SessionPath, future);

        Assert.Null(SessionStateStore.Load(SessionPath));

        SessionStateStore.Save(SessionPath,
            new SessionStateDto(MonoPage.Desktop, null, true, "now"));

        Assert.Contains("\"v\":77", File.ReadAllText(SessionPath)); // не перезаписан
    }

    // ================== ResolveRestoredState ==================

    private static readonly Func<string?, bool> TruePath = _ => true;
    private static readonly Func<string?, bool> FalsePath = _ => false;

    [Fact]
    public void Null_state_resolves_to_desktop_fullscreen_defaults()
    {
        var resolved = SessionStateStore.ResolveRestoredState(null, TruePath);

        Assert.Equal(MonoPage.Desktop, resolved.Page);
        Assert.Null(resolved.FilesPath);
        Assert.True(resolved.IsFullScreen);
    }

    [Fact]
    public void Settings_page_restored_as_desktop_decision()
    {
        var state = new SessionStateDto(MonoPage.Settings, null, false, "now");

        var resolved = SessionStateStore.ResolveRestoredState(state, TruePath);

        // Решение владельца: Настройки не восстанавливаются.
        Assert.Equal(MonoPage.Desktop, resolved.Page);
    }

    [Fact]
    public void Files_page_with_accessible_path_is_kept()
    {
        var state = new SessionStateDto(MonoPage.Files, @"C:\Exists", true, "now");

        var resolved = SessionStateStore.ResolveRestoredState(state, path => path == @"C:\Exists");

        Assert.Equal(MonoPage.Files, resolved.Page);
        Assert.Equal(@"C:\Exists", resolved.FilesPath);
        Assert.True(resolved.IsFullScreen);
    }

    [Fact]
    public void Files_page_with_inaccessible_path_falls_back_to_settings_folder()
    {
        var state = new SessionStateDto(MonoPage.Files, @"C:\Gone", false, "now");

        var resolved = SessionStateStore.ResolveRestoredState(state, _ => false);

        // Решение владельца: недоступная папка → стартовая из настроек (FilesPath=null).
        Assert.Equal(MonoPage.Files, resolved.Page);
        Assert.Null(resolved.FilesPath);
    }

    [Fact]
    public void Drives_pseudo_path_is_kept_without_filesystem_check()
    {
        var state = new SessionStateDto(MonoPage.Files, "::{Drives}", false, "now");

        // Проверка недоступности НЕ должна вызываться для псевдопути.
        var resolved = SessionStateStore.ResolveRestoredState(state, _ => throw new InvalidOperationException("не должен вызываться"));

        Assert.Equal(MonoPage.Files, resolved.Page);
        Assert.Equal("::{Drives}", resolved.FilesPath);
    }

    [Fact]
    public void Blank_files_path_is_null()
    {
        var state = new SessionStateDto(MonoPage.Files, "   ", false, "now");

        var resolved = SessionStateStore.ResolveRestoredState(state, TruePath);

        Assert.Null(resolved.FilesPath);
    }

    [Fact]
    public void Desktop_page_ignores_stale_files_path()
    {
        var state = new SessionStateDto(MonoPage.Desktop, @"C:\Exists", false, "now");

        var resolved = SessionStateStore.ResolveRestoredState(state, TruePath);

        // Сессия закрыта на рабочем столе — папку Files не навязываем.
        Assert.Equal(MonoPage.Desktop, resolved.Page);
        Assert.Null(resolved.FilesPath);
    }

    [Fact]
    public void Unclean_shutdown_flag_is_accepted_for_future_83()
    {
        // Задел под 8.3: параметр принимается, формат и результат не меняются.
        var state = new SessionStateDto(MonoPage.Files, @"C:\Exists", false, "now");

        var clean = SessionStateStore.ResolveRestoredState(state, TruePath, wasUncleanShutdown: false);
        var unclean = SessionStateStore.ResolveRestoredState(state, TruePath, wasUncleanShutdown: true);

        Assert.Equal(clean, unclean);
    }
}
