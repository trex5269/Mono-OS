using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// VersionedFile + миграция хранилищ Stage 7 (Stage 8.4.3):
/// конверт {"v":1,"data":…}, легаси-совместимость, UnknownVersion без перезаписи.
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class VersionedFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_versioned_tests_" + Guid.NewGuid().ToString("N"));

    private string PathFor(string name) => Path.Combine(_dir, name);

    public VersionedFileTests() => Directory.CreateDirectory(_dir);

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

    // ================== VersionedFile ==================

    [Fact]
    public void Write_read_roundtrip_keeps_envelope_version()
    {
        var path = PathFor("env.json");

        VersionedFile.Write(path, new SettingsDto("C:\\Data"));

        var read = VersionedFile.Read<SettingsDto>(path);
        Assert.Equal(VersionedFileStatus.Ok, read.Status);
        Assert.Equal("C:\\Data", read.Value!.FilesStartFolder);

        // На диске действительно конверт v1.
        var raw = JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        Assert.Equal(1, raw.GetProperty("v").GetInt32());
        Assert.True(raw.TryGetProperty("data", out _));
    }

    [Fact]
    public void Legacy_stage7_file_without_envelope_reads_as_ok()
    {
        var path = PathFor("legacy.json");
        // Точная форма файла Stage 7: SettingsDto без конверта.
        File.WriteAllText(path, """{"FilesStartFolder":"C:\\Users"}""");

        var read = VersionedFile.Read<SettingsDto>(path);

        Assert.Equal(VersionedFileStatus.Ok, read.Status);
        Assert.Equal("C:\\Users", read.Value!.FilesStartFolder);
    }

    [Fact]
    public void Legacy_pinned_array_reads_as_ok()
    {
        var path = PathFor("legacy-pinned.json");
        File.WriteAllText(path,
            """[{"LaunchPath":"C:\\a\\app.exe","Name":"App","IconKey":"c:\\a\\app.exe"}]""");

        var read = VersionedFile.Read<List<PinnedAppDto>>(path);

        Assert.Equal(VersionedFileStatus.Ok, read.Status);
        var entry = Assert.Single(read.Value!);
        Assert.Equal("App", entry.Name);
    }

    [Fact]
    public void Missing_file_reports_missing()
    {
        var read = VersionedFile.Read<SettingsDto>(PathFor("absent.json"));

        Assert.Equal(VersionedFileStatus.Missing, read.Status);
        Assert.Null(read.Value);
        Assert.False(read.HasData);
    }

    [Fact]
    public void Future_version_file_is_not_applied_and_not_overwritten()
    {
        var path = PathFor("future.json");
        var future = """{"v":99,"data":{"FilesStartFolder":"C:\\New"}}""";
        File.WriteAllText(path, future);

        var read = VersionedFile.Read<SettingsDto>(path);

        Assert.Equal(VersionedFileStatus.UnknownVersion, read.Status);
        Assert.Null(read.Value);

        // Запись не затирает файл будущей версии (решение владельца).
        VersionedFile.Write(path, new SettingsDto("C:\\Mono"));

        Assert.Equal(future, File.ReadAllText(path).Trim());
    }

    [Fact]
    public void Corrupt_json_reports_corrupt_and_write_replaces_it()
    {
        var path = PathFor("corrupt.json");
        File.WriteAllText(path, "{not valid json");

        var read = VersionedFile.Read<SettingsDto>(path);
        Assert.Equal(VersionedFileStatus.Corrupt, read.Status);

        // Реальное изменение пользователем может перезаписать битый файл.
        VersionedFile.Write(path, new SettingsDto("C:\\Fixed"));
        Assert.Equal(VersionedFileStatus.Ok, VersionedFile.Read<SettingsDto>(path).Status);
    }

    [Fact]
    public void Locked_main_with_good_backup_reads_from_backup()
    {
        var path = PathFor("locked-bak.json");
        File.WriteAllText(path, "{broken");
        File.WriteAllText(path + ".bak",
            """{"v":1,"data":{"FilesStartFolder":"C:\\Backup"}}""");

        using var hold = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.None);

        var read = VersionedFile.Read<SettingsDto>(path);

        Assert.Equal(VersionedFileStatus.FromBackup, read.Status);
        Assert.Equal("C:\\Backup", read.Value!.FilesStartFolder);
        Assert.True(read.HasData);
    }

    // ================== Миграция хранилищ ==================

    [Fact]
    public void SettingsStore_roundtrip_and_legacy_compatibility()
    {
        var path = PathFor("settings.json");

        SettingsStore.Save(path, new SettingsDto("C:\\Docs"));
        Assert.Equal("C:\\Docs", SettingsStore.Load(path)!.FilesStartFolder);

        // Легаси Stage 7 (файл без конверта) читается без потерь.
        var legacyPath = PathFor("settings-legacy.json");
        File.WriteAllText(legacyPath, """{"FilesStartFolder":"C:\\Legacy"}""");
        Assert.Equal("C:\\Legacy", SettingsStore.Load(legacyPath)!.FilesStartFolder);

        Assert.Null(SettingsStore.Load(PathFor("settings-absent.json")));
    }

    [Fact]
    public void PinnedAppsStore_roundtrip_and_legacy_compatibility()
    {
        var path = PathFor("pinned.json");
        var pinned = new List<PinnedAppDto>
        {
            new(@"C:\a\a.exe", "Alpha", @"c:\a\a.exe"),
            new(@"C:\b\b.lnk", "Beta", @"c:\b\b.lnk"),
        };

        PinnedAppsStore.Save(path, pinned);
        Assert.Equal(2, PinnedAppsStore.Load(path).Count);

        var legacyPath = PathFor("pinned-legacy.json");
        File.WriteAllText(legacyPath,
            """[{"LaunchPath":"C:\\a\\app.exe","Name":"App","IconKey":"key"}]""");
        var legacy = PinnedAppsStore.Load(legacyPath);
        Assert.Single(legacy);
        Assert.Equal("App", legacy[0].Name);

        Assert.Empty(PinnedAppsStore.Load(PathFor("pinned-absent.json")));
    }

    [Fact]
    public void AppCatalogCache_roundtrip_and_legacy_compatibility()
    {
        var path = PathFor("appcatalog.json");
        var entries = new List<AppCatalogDto>
        {
            new("id1", "Calculator", "Msix", "aumid", "icon.png"),
            new("id2", "Notepad", "Shell", @"C:\n\n.lnk", null),
        };

        AppCatalogCache.Save(path, entries);
        var loaded = AppCatalogCache.Load(path);
        Assert.NotNull(loaded);
        Assert.Equal(2, loaded.Count);

        var legacyPath = PathFor("appcatalog-legacy.json");
        File.WriteAllText(legacyPath,
            """[{"Id":"x","Name":"X","Kind":"Shell","Target":"C:\\x.lnk","IconPath":null}]""");
        var legacy = AppCatalogCache.Load(legacyPath);
        Assert.NotNull(legacy);
        Assert.Equal("X", legacy[0].Name);

        Assert.Null(AppCatalogCache.Load(PathFor("appcatalog-absent.json")));
    }

    [Fact]
    public void All_stores_survive_save_to_fresh_directory()
    {
        // Каждое хранилище умеет создавать недостающие каталоги (AtomicFile).
        var settingsPath = Path.Combine(_dir, "s1", "settings.json");
        var pinnedPath = Path.Combine(_dir, "s2", "pinned.json");
        var catalogPath = Path.Combine(_dir, "s3", "appcatalog.json");

        SettingsStore.Save(settingsPath, new SettingsDto("C:\\"));
        PinnedAppsStore.Save(pinnedPath, new List<PinnedAppDto>());
        AppCatalogCache.Save(catalogPath, new List<AppCatalogDto>());

        Assert.NotNull(SettingsStore.Load(settingsPath));
        Assert.NotNull(PinnedAppsStore.Load(pinnedPath));
        Assert.NotNull(AppCatalogCache.Load(catalogPath));
    }
}
