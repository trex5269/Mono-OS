using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MonoDesktop.Core;

/// <summary>DTO библиотеки приложений (для JSON-кэша).</summary>
public sealed record AppCatalogDto(
    string Id,
    string Name,
    string Kind,       // "Msix" | "Shell"
    string Target,     // AUMID или путь к .lnk
    string? IconPath); // путь к PNG в кэше иконок (null — нет иконки)

/// <summary>
/// JSON-персист каталога приложений (чистая логика, тестируемая).
/// Кэш ускоряет открытие лаунчера: полное обновление — по требованию.
/// </summary>
public static class AppCatalogCache
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
    };

    public static void Save(string path, IReadOnlyList<AppCatalogDto> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(entries, Options));
    }

    /// <returns>Записи или null (нет файла/битый JSON — кэш пересоберётся).</returns>
    public static List<AppCatalogDto>? Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize<List<AppCatalogDto>>(File.ReadAllText(path), Options);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Дедупликация по имени (регистронезависимо): MSIX имеет приоритет над Shell;
    /// порядок входа сохраняется.
    /// </summary>
    public static List<AppCatalogDto> DedupeByName(IEnumerable<AppCatalogDto> entries)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<AppCatalogDto>();

        foreach (var entry in entries)
        {
            if (seen.Add(entry.Name.Trim()))
            {
                result.Add(entry);
            }
        }

        return result;
    }
}
