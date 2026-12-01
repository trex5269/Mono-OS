using System;
using System.IO;
using System.Text;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Настройки Dock (Stage 11.3): автоскрытие сохраняется, а файлы прежних
/// версий Mono читаются без миграции — у них поля DockAutoHide нет, и оно
/// обязано получить значение по умолчанию (true), а не false.
/// </summary>
public sealed class SettingsStoreDockTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_settings_dock_" + Guid.NewGuid().ToString("N"));

    private string PathFor(string name) => Path.Combine(_dir, name);

    public SettingsStoreDockTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch
        {
            // Временный каталог мог быть уже убран — тест не зависит от этого.
        }
    }

    [Fact]
    public void Dock_auto_hide_survives_round_trip()
    {
        var path = PathFor("settings.json");

        SettingsStore.Save(path, new SettingsDto(@"C:\Data", DockAutoHide: false));
        var loaded = SettingsStore.Load(path);

        Assert.NotNull(loaded);
        Assert.False(loaded!.DockAutoHide);
        Assert.Equal(@"C:\Data", loaded.FilesStartFolder);
    }

    [Fact]
    public void Enabled_value_survives_round_trip()
    {
        var path = PathFor("settings.json");

        SettingsStore.Save(path, new SettingsDto(@"C:\Data", DockAutoHide: true));

        Assert.True(SettingsStore.Load(path)!.DockAutoHide);
    }

    /// <summary>
    /// Файл Stage 8 (только FilesStartFolder) читается штатно: новое поле
    /// получает дефолт true. Без этого у существующих пользователей Dock
    /// внезапно перестал бы скрываться.
    /// </summary>
    [Fact]
    public void Legacy_settings_without_dock_field_default_to_auto_hide()
    {
        var path = PathFor("legacy.json");
        VersionedFile.Write(path, new LegacySettingsDto(@"C:\Old"));

        var loaded = SettingsStore.Load(path);

        Assert.NotNull(loaded);
        Assert.True(loaded!.DockAutoHide);
        Assert.Equal(@"C:\Old", loaded.FilesStartFolder);
        Assert.Equal(SettingsDto.DefaultDockMagnification, loaded.DockMagnification);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    public void Dock_magnification_survives_round_trip(double magnification)
    {
        var path = PathFor("magnification.json");

        SettingsStore.Save(path, new SettingsDto(@"C:\Data", DockMagnification: magnification));

        Assert.Equal(magnification, SettingsStore.Load(path)!.DockMagnification);
    }

    /// <summary>Сырой JSON без поля — тоже даёт автоскрытие включённым.</summary>
    [Fact]
    public void Raw_json_without_field_defaults_to_auto_hide()
    {
        var path = PathFor("raw.json");
        File.WriteAllText(path, "{\"v\":1,\"data\":{\"FilesStartFolder\":\"C:\\\\Raw\"}}",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var loaded = SettingsStore.Load(path);

        Assert.NotNull(loaded);
        Assert.True(loaded!.DockAutoHide);
    }

    /// <summary>Отсутствующий файл — настройки по умолчанию, без исключения.</summary>
    [Fact]
    public void Missing_file_yields_null_and_no_throw()
    {
        Assert.Null(SettingsStore.Load(PathFor("absent.json")));
    }

    /// <summary>DTO прежней версии: только папка — ровно то, что писал Stage 8.</summary>
    private sealed record LegacySettingsDto(string FilesStartFolder);
}
