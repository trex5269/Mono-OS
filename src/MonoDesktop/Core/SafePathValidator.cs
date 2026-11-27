using System;
using System.IO;

namespace MonoDesktop.Core;

/// <summary>
/// Защита от Zip Slip и аналогичных атак при извлечении архивов:
/// пути записей нормализуются и обязаны оставаться внутри целевой папки.
/// Нарушение → запись пропускается (не исключение), список проблем возвращается UI.
/// </summary>
public static class SafePathValidator
{
    /// <summary>Валиден ли путь записи относительно целевой папки.</summary>
    public static bool IsEntryPathSafe(string entryPath, string targetDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);

        // Windows-специфика: прямой слэш в записях архивов → нормализуем.
        var normalized = entryPath.Replace('/', Path.DirectorySeparatorChar);

        // Абсолютные пути (C:\, \\server, /abs) и двоеточия (C:evil.txt) — запрещены.
        if (Path.IsPathRooted(normalized)
            || normalized.Contains(':'))
        {
            return false;
        }

        // Имя диска внутри относительного пути («C:evil.txt») — запрещено.
        foreach (var ch in normalized)
        {
            if (ch == ':')
            {
                return false;
            }
        }

        try
        {
            // Целевая папка — с гарантированным хвостовым сепаратором:
            // закрывает и «.»-сегменты, и префикс-атаку (target «here» vs «hereevil»).
            var fullTarget = Path.GetFullPath(targetDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            var fullEntry = Path.GetFullPath(Path.Combine(fullTarget, normalized));

            // Итог обязан лежать строго внутри целевой папки.
            return fullEntry.StartsWith(fullTarget, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            // Некорректные символы/паттерны пути.
            return false;
        }
    }

    /// <summary>Безопасный абсолютный путь записи или null, если путь небезопасен.</summary>
    public static string? GetSafeTargetPath(string entryPath, string targetDirectory)
    {
        if (!IsEntryPathSafe(entryPath, targetDirectory))
        {
            return null;
        }

        var normalized = entryPath.Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.Combine(
            Path.GetFullPath(targetDirectory), normalized));
    }
}
