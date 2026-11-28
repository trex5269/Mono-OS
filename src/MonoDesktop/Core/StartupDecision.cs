using System;

namespace MonoDesktop.Core;

/// <summary>Диалоговый сценарий при старте (Stage 8.3.3; UI — 8.3.4).</summary>
public enum RecoveryDialogKind
{
    /// <summary>Диалог не нужен.</summary>
    None,

    /// <summary>Спросить: восстановить сессию или начать заново.</summary>
    SessionRestore,

    /// <summary>Предложить безопасный режим (3+ аварии подряд).</summary>
    SafeMode,
}

/// <summary>Оценка старта: что произошло и что предлагать пользователю.</summary>
/// <param name="Health">Состояние прошлого запуска.</param>
/// <param name="UncleanStreak">Аварийных стартов подряд (с учётом текущего).</param>
/// <param name="HasSession">Есть снимок сессии для восстановления.</param>
/// <param name="SafeMode">Текущий запуск — безопасный режим.</param>
/// <param name="Dialog">Какой диалог показывать (реализация — 8.3.4).</param>
/// <param name="ApplySessionAutomatically">
/// Применять сессию без вопросов. До 8.3.4: истинно только для не-аварийных
/// запусков и для аварийных ниже порога (сохраняем поведение 8.2); после 8.3.4
/// решение принимает диалог, а safe mode это поле не использует.
/// </param>
public sealed record StartupAssessment(
    HeartbeatHealth Health,
    int UncleanStreak,
    bool HasSession,
    bool SafeMode,
    RecoveryDialogKind Dialog,
    bool ApplySessionAutomatically);

/// <summary>
/// Чистое решение о старте (Stage 8.3.3) — без UI и файловых операций.
///
/// Правила:
/// 1. `--safe-mode` от пользователя → safe mode без вопросов.
/// 2. Possибельно аварийный запуск + 3 подряд → предложить safe mode.
/// 3. Аварийный запуск ниже порога + есть сессия → диалог восстановления (8.3.4),
///    до его реализации — обычное восстановление 8.2.
/// 4. Битый/неизвестный heartbeat — НЕ авария: обычный запуск.
/// 5. Safe mode НЕ удаляет и НЕ сбрасывает данные — только пропускает восстановление.
/// </summary>
public static class StartupDecision
{
    public static StartupAssessment Decide(
        HeartbeatHealth health,
        int uncleanStreak,
        bool hasSession,
        bool safeModeRequestedByUser)
    {
        if (safeModeRequestedByUser)
        {
            return new StartupAssessment(
                health, uncleanStreak, hasSession,
                SafeMode: true,
                Dialog: RecoveryDialogKind.None,
                ApplySessionAutomatically: false);
        }

        if (health == HeartbeatHealth.PossiblyUnclean)
        {
            if (uncleanStreak >= RecoveryStateStore.SafeModeThreshold)
            {
                return new StartupAssessment(
                    health, uncleanStreak, hasSession,
                    SafeMode: true,
                    Dialog: RecoveryDialogKind.SafeMode,
                    ApplySessionAutomatically: false);
            }

            return new StartupAssessment(
                health, uncleanStreak, hasSession,
                SafeMode: false,
                Dialog: hasSession ? RecoveryDialogKind.SessionRestore : RecoveryDialogKind.None,
                ApplySessionAutomatically: hasSession);
        }

        // FirstRun / CleanExit / AnotherInstanceAlive / Unreadable — не авария.
        return new StartupAssessment(
            health, uncleanStreak, hasSession,
            SafeMode: false,
            Dialog: RecoveryDialogKind.None,
            ApplySessionAutomatically: hasSession);
    }
}
