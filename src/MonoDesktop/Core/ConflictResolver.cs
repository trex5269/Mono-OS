using System;

namespace MonoDesktop.Core;

/// <summary>Решение при конфликте имён при копировании/перемещении/извлечении.</summary>
public enum ConflictDecision
{
    Overwrite,
    Skip,
    KeepBoth,
    Cancel,
}

/// <summary>Глобальная политика, когда пользователь отметил «для всех».</summary>
public enum ConflictPolicy
{
    Ask,        // спрашивать по каждому файлу
    OverwriteAll,
    SkipAll,
    Cancel,
}

/// <summary>Описание конфликта: цель уже существует.</summary>
public sealed record ConflictInfo(string TargetPath, long ExistingSizeBytes, long NewSizeBytes);

/// <summary>
/// Чистая матрица решений конфликтов (без UI): чем решил пользователь,
/// какая политика «для всех» действует. Покрывается unit-тестами.
/// </summary>
public static class ConflictResolver
{
    /// <summary>
    /// Возвращает решение для конкретного конфликта, либо null — если нужен
    /// вопрос пользователю (политика Ask).
    /// </summary>
    public static ConflictDecision? Decide(ConflictPolicy policy, ConflictInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        return policy switch
        {
            ConflictPolicy.OverwriteAll => ConflictDecision.Overwrite,
            ConflictPolicy.SkipAll => ConflictDecision.Skip,
            ConflictPolicy.Cancel => ConflictDecision.Cancel,
            ConflictPolicy.Ask => null,
            _ => throw new ArgumentOutOfRangeException(nameof(policy)),
        };
    }

    /// <summary>Итоговая политика после ответа пользователя на диалог.</summary>
    public static ConflictPolicy Apply(ConflictPolicy current, ConflictDecision decision, bool applyToAll)
    {
        if (!applyToAll || decision is ConflictDecision.Cancel)
        {
            return current;
        }

        return decision switch
        {
            ConflictDecision.Overwrite => ConflictPolicy.OverwriteAll,
            ConflictDecision.Skip => ConflictPolicy.SkipAll,
            ConflictDecision.KeepBoth => ConflictPolicy.Ask, // KeepBoth всегда по-файлово
            _ => current,
        };
    }

    /// <summary>Целевой путь для KeepBoth: «name (1).ext», «name (2).ext» —
    /// существующий счётчик « (N)» в имени заменяется.</summary>
    public static string BuildKeepBothPath(string targetPath, int attempt)
    {
        if (attempt < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(attempt));
        }

        var directory = System.IO.Path.GetDirectoryName(targetPath) ?? string.Empty;
        var fileName = System.IO.Path.GetFileNameWithoutExtension(targetPath);
        var extension = System.IO.Path.GetExtension(targetPath);

        // «file (3)» → «file», затем новый счётчик.
        fileName = System.Text.RegularExpressions.Regex
            .Replace(fileName, @" \(\d+\)$", string.Empty);

        return System.IO.Path.Combine(directory, $"{fileName} ({attempt}){extension}");
    }
}
