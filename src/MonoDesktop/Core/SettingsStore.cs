using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MonoDesktop.Core;

/// <summary>DTO настроек Mono (JSON-файл в %LocalAppData%\MonoOS).</summary>
public sealed record SettingsDto(string FilesStartFolder);

/// <summary>
/// JSON-хранилище настроек Mono (чистая логика — тестируемая).
/// Тема хранится в реестре через ThemeService — здесь только остальное.
/// </summary>
public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
    };

    public static void Save(string path, SettingsDto settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(settings, Options));
    }

    /// <returns>Настройки или null (нет файла/битый JSON).</returns>
    public static SettingsDto? Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<SettingsDto>(File.ReadAllText(path), Options);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
