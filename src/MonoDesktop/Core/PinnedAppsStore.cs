using System;
using System.Collections.Generic;

namespace MonoDesktop.Core;

/// <summary>DTO закреплённого приложения дока.</summary>
public sealed record PinnedAppDto(
    string LaunchPath,  // exe или .lnk — путь запуска
    string Name,        // отображаемое имя
    string IconKey);    // ключ иконки (путь запуска, lower)

/// <summary>
/// JSON-хранилище закреплённых приложений дока
/// (%LocalAppData%\MonoOS\pinned.json). Чистая логика — тестируемая.
/// Пишет через AtomicFile (атомарно, с .bak), читает через VersionedFile
/// (легаси Stage 7 без конверта принимается).
/// </summary>
public static class PinnedAppsStore
{
    public static void Save(string path, IReadOnlyList<PinnedAppDto> pinned)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(pinned);
        VersionedFile.Write(path, pinned);
    }

    /// <returns>Закрепления или пустой список (нет файла/битый JSON).</returns>
    public static List<PinnedAppDto> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<PinnedAppDto>>(path).Value
               ?? new List<PinnedAppDto>();
    }

    /// <summary>Нормализация пути запуска для ключей/сопоставления (case-insensitive).</summary>
    public static string NormalizeKey(string path)
        => path.Trim().ToLowerInvariant();
}
