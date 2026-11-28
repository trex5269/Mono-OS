using System;

namespace MonoDesktop.Core;

/// <summary>Счётчик аварийных стартов (Stage 8.3.1) для Safe Mode.</summary>
/// <param name="ConsecutiveUncleanStarts">Сколько раз подряд Mono стартовал после аварии.</param>
/// <param name="LastUncleanUtc">Время последнего аварийного старта (UTC, ISO 8601).</param>
public sealed record RecoveryStateDto(
    int ConsecutiveUncleanStarts,
    string? LastUncleanUtc);

/// <summary>
/// Состояние восстановления (Stage 8.3): счётчик аварий подряд и порог Safe Mode.
/// Пишется атомарно через VersionedFile (все гарантии 8.4.4).
///
/// Safe Mode на этом этапе означает ТОЛЬКО пропуск восстановления сессии —
/// он не сбрасывает настройки, не удаляет файлы и не отключает функции.
/// </summary>
public static class RecoveryStateStore
{
    /// <summary>Порог подряд аварийных стартов для рекомендации Safe Mode (решение владельца).</summary>
    public const int SafeModeThreshold = 3;

    /// <summary>
    /// Загружает состояние; повреждённое/отсутствующее — нулевой счётчик.
    /// Только основной файл, БЕЗ .bak: устаревший резерв мог бы «воскресить»
    /// старый аварийный streak и ложно рекомендовать Safe Mode.
    /// </summary>
    public static RecoveryStateDto Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadPrimaryOnly<RecoveryStateDto>(path).Value
               ?? new RecoveryStateDto(0, null);
    }

    /// <summary>Регистрирует аварийный старт: счётчик +1.</summary>
    public static RecoveryStateDto RegisterUncleanStart(string path, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var current = Load(path);
        var next = new RecoveryStateDto(
            ConsecutiveUncleanStarts: current.ConsecutiveUncleanStarts + 1,
            LastUncleanUtc: nowUtc.ToUniversalTime().ToString("O"));

        VersionedFile.Write(path, next);
        return next;
    }

    /// <summary>Регистрирует штатный выход: счётчик обнуляется.</summary>
    public static RecoveryStateDto RegisterCleanExit(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var next = new RecoveryStateDto(0, null);
        VersionedFile.Write(path, next);
        return next;
    }

    /// <summary>Рекомендовать ли Safe Mode по текущему счётчику.</summary>
    public static bool IsSafeModeRecommended(RecoveryStateDto state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.ConsecutiveUncleanStarts >= SafeModeThreshold;
    }
}
