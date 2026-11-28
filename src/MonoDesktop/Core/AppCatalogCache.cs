using System;
using System.Collections.Generic;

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
/// Пишет через AtomicFile (атомарно, с .bak), читает через VersionedFile
/// (легаси Stage 7 без конверта принимается).
/// </summary>
public static class AppCatalogCache
{
    public static void Save(string path, IReadOnlyList<AppCatalogDto> entries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(entries);
        VersionedFile.Write(path, entries);
    }

    /// <returns>Записи или null (нет файла/битый JSON — кэш пересоберётся).</returns>
    public static List<AppCatalogDto>? Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<AppCatalogDto>>(path).Value;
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
