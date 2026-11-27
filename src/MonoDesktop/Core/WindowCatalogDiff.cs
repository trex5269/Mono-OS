using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>Разница двух снапшотов окон (чистая логика, тестируемая).</summary>
public sealed record WindowDiff(
    IReadOnlyList<WindowInfo> Added,
    IReadOnlyList<WindowInfo> Removed,
    IReadOnlyList<WindowInfo> Updated);

public static class WindowCatalogDiff
{
    /// <summary>Сравнивает текущий и новый снапшоты по ключу (hwnd).</summary>
    public static WindowDiff Diff(
        IReadOnlyList<WindowInfo> current,
        IReadOnlyList<WindowInfo> next)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(next);

        var currentByKey = current.ToDictionary(w => w.Key, w => w);
        var nextByKey = next.ToDictionary(w => w.Key, w => w);

        var added = nextByKey.Values
            .Where(w => !currentByKey.ContainsKey(w.Key))
            .ToList();

        var removed = currentByKey.Values
            .Where(w => !nextByKey.ContainsKey(w.Key))
            .ToList();

        var updated = nextByKey.Values
            .Where(w => currentByKey.TryGetValue(w.Key, out var old)
                        && !string.Equals(old.Title, w.Title, StringComparison.Ordinal))
            .ToList();

        return new WindowDiff(added, removed, updated);
    }
}
