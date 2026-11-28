using System.Collections.Generic;
using System.Linq;
using MonoDesktop.Core;

namespace MonoDesktop.Services;

/// <summary>
/// Снимки самовосстановлений хранилищ для UI (Stage 8.4.4):
/// Настройки показывают, что произошло с файлами данных.
/// Ничего не изменяет — только собирает журнал VersionedFile.
/// </summary>
public sealed class DataRecoveryService
{
    /// <summary>Уведомления текущего запуска (пусто — проблем не было).</summary>
    public IReadOnlyList<string> GetNotices()
        => DataHealthNotices.DescribeAll(VersionedFile.Healings);

    /// <summary>Была ли хоть одна неприятность с файлами данных в этом запуске.</summary>
    public bool HasNotices => VersionedFile.Healings.Count > 0;

    /// <summary>Одна строка со всеми уведомлениями (для StatusText).</summary>
    public string GetNoticeLine()
        => string.Join(" ", GetNotices().Select(text => text));
}
