using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MonoDesktop.Core;

/// <summary>DTO настроек Mono (JSON-конверт, Stage 8.4: {"v":1,"data":{…}}).</summary>
public sealed record SettingsDto(string FilesStartFolder);

/// <summary>
/// JSON-хранилище настроек Mono (%LocalAppData%\MonoOS\settings.json).
/// Чистая логика — тестируемая. Пишет через AtomicFile (атомарно, с .bak),
/// читает через VersionedFile (легаси Stage 7 без конверта принимается).
/// Тема хранится в реестре через ThemeService — здесь только остальное.
/// </summary>
public static class SettingsStore
{
    public static void Save(string path, SettingsDto settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        VersionedFile.Write(path, settings);
    }

    /// <returns>Настройки или null (нет файла/битый JSON).</returns>
    public static SettingsDto? Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<SettingsDto>(path).Value;
    }
}
