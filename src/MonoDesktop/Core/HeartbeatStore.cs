using System;
using System.IO;

namespace MonoDesktop.Core;

/// <summary>Heartbeat живого процесса Mono (Stage 8.3.1).</summary>
/// <param name="OwnerId">Уникальный идентификатор процесса-владельца heartbeat.</param>
/// <param name="Pid">PID процесса.</param>
/// <param name="ExePath">Полный путь к исполняемому файлу Mono (защита от PID-reuse).</param>
/// <param name="StartedUtc">Время старта процесса (UTC, ISO 8601).</param>
/// <param name="LastSeenUtc">Последнее обновление heartbeat (UTC, ISO 8601).</param>
/// <param name="CleanExit">true — процесс завершился штатно (выставляется только владельцем).</param>
public sealed record HeartbeatDto(
    string OwnerId,
    int Pid,
    string ExePath,
    string StartedUtc,
    string LastSeenUtc,
    bool CleanExit);

/// <summary>Результат оценки предыдущего heartbeat при старте.</summary>
public enum HeartbeatHealth
{
    /// <summary>Файла нет — первый запуск (не авария).</summary>
    FirstRun,

    /// <summary>Прошлый процесс завершился штатно (не авария).</summary>
    CleanExit,

    /// <summary>Прошлый процесс МОГ завершиться аварийно; решение — после PID-проверки.</summary>
    PossiblyUnclean,

    /// <summary>Предыдущий процесс ещё жив (второй экземпляр) — не авария, heartbeat не трогаем.</summary>
    AnotherInstanceAlive,

    /// <summary>Файл повреждён/несовместим — трактуем как НЕ аварию (метаданные не наказывают).</summary>
    Unreadable,
}

/// <summary>Оценка предыдущего heartbeat + признак права владения.</summary>
/// <param name="Health">Состояние прошлого запуска.</param>
/// <param name="Previous">Предыдущий heartbeat (null — нет/нечитаем).</param>
/// <param name="CanOwnHeartbeat">true — этот процесс становится владельцем heartbeat.</param>
public sealed record HeartbeatEvaluation(
    HeartbeatHealth Health,
    HeartbeatDto? Previous,
    bool CanOwnHeartbeat);

/// <summary>
/// Heartbeat-файл приложения (Stage 8.3.1): детект аварийного завершения.
///
/// Правила:
/// 1. Единственный владелец: каждый процесс при старте претендует на владение;
///    если предыдущий владелец ещё жив — новый процесс НЕ пишет heartbeat.
/// 2. «Чистый выход» выставляет ТОЛЬКО владелец (иначе второй экземпляр
///    оклеветал бы первый).
/// 3. Повреждённый/несовместимый файл — НЕ авария (данные метаданных
///    не должны приводить к решениям о сбросе чего-либо).
/// 4. Пишется через VersionedFile/AtomicFile (атомарно, с .bak).
/// </summary>
public static class HeartbeatStore
{
    /// <summary>Допустимое расхождение времени старта процесса, сек.</summary>
    public const int StartTimeToleranceSeconds = 2;

    /// <summary>Создаёт новый heartbeat-снимок текущего процесса.</summary>
    public static HeartbeatDto Create(
        string ownerId, int pid, string exePath, DateTime startedUtc, DateTime nowUtc)
        => new(
            OwnerId: ownerId,
            Pid: pid,
            ExePath: exePath,
            StartedUtc: startedUtc.ToUniversalTime().ToString("O"),
            LastSeenUtc: nowUtc.ToUniversalTime().ToString("O"),
            CleanExit: false);

    /// <summary>
    /// Оценивает предыдущий heartbeat. <paramref name="isPreviousAlive"/> —
    /// результат Platform-проверки PID+пути+времени старта (см. ProcessIdentityInterop).
    /// </summary>
    public static HeartbeatEvaluation Evaluate(string path, Func<HeartbeatDto, bool> isPreviousAlive)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(isPreviousAlive);

        // Метаданные процесса: только основной файл, БЕЗ .bak-отката
        // (старое резервное состояние дало бы ложную «аварию»).
        var read = VersionedFile.ReadPrimaryOnly<HeartbeatDto>(path);
        switch (read.Status)
        {
            case VersionedFileStatus.Missing:
                return new HeartbeatEvaluation(HeartbeatHealth.FirstRun, null, CanOwnHeartbeat: true);

            case VersionedFileStatus.Corrupt:
            case VersionedFileStatus.UnknownVersion:
                // Метаданные не должны наказывать пользователя: не авария.
                return new HeartbeatEvaluation(HeartbeatHealth.Unreadable, null, CanOwnHeartbeat: true);

            case VersionedFileStatus.Unavailable:
                // Файл заблокирован: не знаем состояния — не объявляем аварию,
                // но и владение не берём (не перетираем чужой файл).
                return new HeartbeatEvaluation(HeartbeatHealth.Unreadable, null, CanOwnHeartbeat: false);
        }

        var previous = read.Value!;
        if (previous.CleanExit)
        {
            return new HeartbeatEvaluation(HeartbeatHealth.CleanExit, previous, CanOwnHeartbeat: true);
        }

        if (isPreviousAlive(previous))
        {
            // Второй экземпляр: чужой heartbeat не трогаем.
            return new HeartbeatEvaluation(
                HeartbeatHealth.AnotherInstanceAlive, previous, CanOwnHeartbeat: false);
        }

        return new HeartbeatEvaluation(
            HeartbeatHealth.PossiblyUnclean, previous, CanOwnHeartbeat: true);
    }

    /// <summary>Пишет heartbeat нового владельца (cleanExit=false).</summary>
    public static void BeginOwnership(string path, HeartbeatDto heartbeat)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(heartbeat);

        if (heartbeat.CleanExit)
        {
            throw new ArgumentException(
                "Новый heartbeat не может начинаться как CleanExit.", nameof(heartbeat));
        }

        VersionedFile.Write(path, heartbeat);
    }

    /// <summary>
    /// Обновляет LastSeenUtc, ТОЛЬКО если файл принадлежит нашему OwnerId.
    /// Возвращает false, если владелец сменился (чужой heartbeat не перезаписываем).
    /// </summary>
    public static bool TryUpdateLastSeen(string path, string ownerId, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        // Только основной файл: запись поверх содержимого .bak воскресила бы
        // устаревший heartbeat другого процесса.
        var read = VersionedFile.ReadPrimaryOnly<HeartbeatDto>(path);
        if (!read.HasData || read.Value!.OwnerId != ownerId)
        {
            return false;
        }

        VersionedFile.Write(path, read.Value with
        {
            LastSeenUtc = nowUtc.ToUniversalTime().ToString("O"),
        });
        return true;
    }

    /// <summary>
    /// Помечает штатный выход. Выставляется ТОЛЬКО владельцем:
    /// второй экземпляр не может объявить чужой процесс завершённым чисто.
    /// </summary>
    public static bool TryMarkCleanExit(string path, string ownerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerId);

        var read = VersionedFile.ReadPrimaryOnly<HeartbeatDto>(path);
        if (!read.HasData || read.Value!.OwnerId != ownerId)
        {
            return false;
        }

        VersionedFile.Write(path, read.Value with { CleanExit = true });
        return true;
    }

    /// <summary>Загружает heartbeat (null — нет/нечитаем). Только основной файл, без .bak.</summary>
    public static HeartbeatDto? Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadPrimaryOnly<HeartbeatDto>(path).Value;
    }
}
