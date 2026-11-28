using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>Ярлык на рабочем столе Mono (Stage 9.1).</summary>
/// <param name="Id">Стабильный идентификатор ярлыка (id приложения).</param>
/// <param name="Name">Отображаемое имя.</param>
/// <param name="Kind">Тип запуска: "Msix" | "Shell" | "Mono".</param>
/// <param name="Target">AUMID / путь .exe/.lnk / идентификатор встроенного приложения.</param>
/// <param name="IconKey">Ключ иконки (для Mono-приложений — glyph).</param>
/// <param name="Column">Колонка сетки (0..).</param>
/// <param name="Row">Строка сетки (0..).</param>
public sealed record DesktopShortcutDto(
    string Id,
    string Name,
    string Kind,
    string Target,
    string IconKey,
    int Column,
    int Row);

/// <summary>
/// Чистая логика раскладки ярлыков рабочего стола (Stage 9.1):
/// поиск свободной ячейки, перемещение с обменом местами, нормализация.
/// Без файлов и UI — полностью тестируемая.
/// </summary>
public static class DesktopShortcutLayout
{
    /// <summary>Ячейка занята другим ярлыком?</summary>
    public static bool IsOccupied(
        IReadOnlyList<DesktopShortcutDto> shortcuts, int column, int row, string? exceptId = null)
        => shortcuts.Any(s =>
            s.Column == column && s.Row == row &&
            !string.Equals(s.Id, exceptId, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Свободная ячейка: сверху вниз, затем вправо (как в Windows).
    /// </summary>
    public static (int Column, int Row) FirstFreeCell(
        IReadOnlyList<DesktopShortcutDto> shortcuts, int rows)
    {
        var safeRows = Math.Max(1, rows);

        for (var column = 0; column < 64; column++)
        {
            for (var row = 0; row < safeRows; row++)
            {
                if (!IsOccupied(shortcuts, column, row))
                {
                    return (column, row);
                }
            }
        }

        return (0, 0);
    }

    /// <summary>
    /// Перемещение ярлыка в ячейку. Если ячейка занята другим — обмен местами
    /// (никаких «исчезновений» ярлыков).
    /// </summary>
    public static IReadOnlyList<DesktopShortcutDto> Move(
        IReadOnlyList<DesktopShortcutDto> shortcuts,
        string id,
        int column,
        int row)
    {
        var moving = shortcuts.FirstOrDefault(s =>
            string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
        if (moving is null)
        {
            return shortcuts;
        }

        var occupant = shortcuts.FirstOrDefault(s =>
            s.Column == column && s.Row == row &&
            !string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

        var result = new List<DesktopShortcutDto>(shortcuts.Count);
        foreach (var shortcut in shortcuts)
        {
            if (string.Equals(shortcut.Id, moving.Id, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(shortcut with { Column = Math.Max(0, column), Row = Math.Max(0, row) });
            }
            else if (occupant is not null &&
                     string.Equals(shortcut.Id, occupant.Id, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(shortcut with { Column = moving.Column, Row = moving.Row });
            }
            else
            {
                result.Add(shortcut);
            }
        }

        return result;
    }

    /// <summary>Добавляет ярлык в первую свободную ячейку; дубликат по Id игнорируется.</summary>
    public static IReadOnlyList<DesktopShortcutDto> Add(
        IReadOnlyList<DesktopShortcutDto> shortcuts,
        DesktopShortcutDto shortcut,
        int rows)
    {
        if (shortcuts.Any(s => string.Equals(s.Id, shortcut.Id, StringComparison.OrdinalIgnoreCase)))
        {
            return shortcuts;
        }

        var cell = FirstFreeCell(shortcuts, rows);
        var result = new List<DesktopShortcutDto>(shortcuts)
        {
            shortcut with { Column = cell.Column, Row = cell.Row },
        };
        return result;
    }

    /// <summary>Удаляет ярлык по Id (сами приложения не затрагиваются).</summary>
    public static IReadOnlyList<DesktopShortcutDto> Remove(
        IReadOnlyList<DesktopShortcutDto> shortcuts, string id)
        => shortcuts
            .Where(s => !string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>
    /// Нормализация после загрузки: отрицательные координаты → 0,
    /// коллизии ячеек разводятся в свободные (данные не теряются).
    /// </summary>
    public static IReadOnlyList<DesktopShortcutDto> Normalize(
        IReadOnlyList<DesktopShortcutDto> shortcuts, int rows)
    {
        var result = new List<DesktopShortcutDto>(shortcuts.Count);
        var used = new HashSet<(int, int)>();

        foreach (var shortcut in shortcuts)
        {
            var column = Math.Max(0, shortcut.Column);
            var row = Math.Max(0, shortcut.Row);

            if (used.Contains((column, row)))
            {
                var cell = FirstFreeCell(result, rows);
                column = cell.Column;
                row = cell.Row;
            }

            used.Add((column, row));
            result.Add(shortcut with { Column = column, Row = row });
        }

        return result;
    }
}

/// <summary>
/// Хранилище ярлыков рабочего стола (Stage 9.1): JSON-конверт v1 через
/// VersionedFile (атомарно, .bak, политика битых файлов из 8.4.4).
/// Удаление ярлыка никогда не удаляет установленное приложение.
/// </summary>
public static class DesktopShortcutsStore
{
    /// <summary>Читает ярлыки; повреждённый/отсутствующий файл → пустой список.</summary>
    public static List<DesktopShortcutDto> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<DesktopShortcutDto>>(path).Value
               ?? new List<DesktopShortcutDto>();
    }

    /// <summary>Сохраняет ярлыки (атомарно, с предыдущей версией в .bak).</summary>
    public static void Save(string path, IReadOnlyList<DesktopShortcutDto> shortcuts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(shortcuts);
        VersionedFile.Write(path, shortcuts);
    }
}
