using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MonoDesktop.Core;

/// <summary>DTO закреплённого приложения дока.</summary>
public sealed record PinnedAppDto(
    string LaunchPath,  // exe или .lnk — путь запуска
    string Name,        // отображаемое имя
    string IconKey);    // ключ иконки (путь запуска, lower)

/// <summary>
/// JSON-хранилище закреплённых приложений дока
/// (%LocalAppData%\MonoOS\pinned.json). Чистая логика — тестируемая.
/// </summary>
public static class PinnedAppsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
    };

    public static void Save(string path, IReadOnlyList<PinnedAppDto> pinned)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(pinned, Options));
    }

    /// <returns>Закрепления или пустой список (нет файла/битый JSON).</returns>
    public static List<PinnedAppDto> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new List<PinnedAppDto>();
            }

            return JsonSerializer.Deserialize<List<PinnedAppDto>>(File.ReadAllText(path), Options)
                   ?? new List<PinnedAppDto>();
        }
        catch (Exception)
        {
            return new List<PinnedAppDto>();
        }
    }

    /// <summary>Нормализация пути запуска для ключей/сопоставления (case-insensitive).</summary>
    public static string NormalizeKey(string path)
        => path.Trim().ToLowerInvariant();
}
