using System;

namespace MonoDesktop.Core;

/// <summary>Чистый поиск по имени (без WinUI) — покрывается unit-тестами.</summary>
public static class MonoPathMatcher
{
    /// <summary>
    /// Подстрочное совпадение имени с запросом без учёта регистра.
    /// Пустой/нулевой запрос соответствует всему.
    /// </summary>
    public static bool Matches(string? name, string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return name?.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) == true;
    }
}
