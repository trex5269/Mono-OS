using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;
using MonoDesktop.Core;
using MonoDesktop.Platform;

namespace MonoDesktop.Services;

/// <summary>
/// Восстановление после аварий (Stage 8.3.3): оценка прошлого запуска,
/// единственный владелец heartbeat, счётчик аварий, безопасный выход.
///
/// Жизненный цикл:
/// 1. <see cref="AssessStartupAndBeginTracking"/> на старте: читает предыдущий
///    heartbeat (PID+путь+время старта — защита от PID-reuse), регистрирует
///    аварийный старт при необходимости, становится владельцем heartbeat
///    (кроме случая живого второго экземпляра — тогда НИЧЕГО не пишет).
/// 2. Heartbeat обновляется раз в 15 с в фоновом потоке (UI не блокируется).
/// 3. <see cref="MarkCleanExit"/> из Closed и SessionEnding: cleanExit=true
///    (только владелец) + счётчик аварий = 0. Идемпотентно, потокобезопасно.
///
/// Ни один метод не бросает: recovery-сбой не может помешать запуску/выходу.
/// Safe mode здесь — только флаг для ShellWindow (пропуск восстановления сессии),
/// никаких удалений/сбросов данных не выполняется.
/// </summary>
public sealed class RecoveryService : IDisposable
{
    /// <summary>Интервал обновления heartbeat (решение владельца).</summary>
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(15);

    private readonly string _heartbeatPath;
    private readonly string _recoveryPath;
    private readonly string _sessionPath;
    private readonly object _gate = new();

    private string? _ownerId;
    private DispatcherQueueTimer? _timer;
    private bool _cleanExitMarked;
    private bool _disposed;

    public RecoveryService(
        string? heartbeatPath = null,
        string? recoveryPath = null,
        string? sessionPath = null)
    {
        _heartbeatPath = heartbeatPath ?? MonoDataPaths.Default.HeartbeatFile;
        _recoveryPath = recoveryPath ?? MonoDataPaths.Default.RecoveryStateFile;
        _sessionPath = sessionPath ?? MonoDataPaths.Default.SessionFile;
    }

    /// <summary>Последняя оценка старта (null — ещё не оценивали).</summary>
    public StartupAssessment? LastAssessment { get; private set; }

    /// <summary>
    /// Активен ли безопасный режим в ТЕКУЩЕМ запуске (Stage 8.3.4).
    /// Safe Mode = пропуск восстановления сессии; настройки/файлы не меняются.
    /// </summary>
    public bool SafeModeActive { get; private set; }

    /// <summary>Смена индикатора Safe Mode (для дока/меню).</summary>
    public event EventHandler<bool>? SafeModeChanged;

    /// <summary>
    /// Пользователь выбрал «Обычный запуск» в диалоге Safe Mode (Stage 8.3.4):
    /// индикатор гаснет, восстановление применяется вызывающей стороной.
    /// </summary>
    public void DisableSafeMode()
    {
        if (!SafeModeActive)
        {
            return;
        }

        SafeModeActive = false;
        try
        {
            SafeModeChanged?.Invoke(this, false);
        }
        catch (Exception)
        {
        }
    }

    private void SetSafeModeActive(bool value)
    {
        if (SafeModeActive == value)
        {
            return;
        }

        SafeModeActive = value;
        try
        {
            SafeModeChanged?.Invoke(this, value);
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Этот процесс владеет heartbeat (false — жив второй экземпляр).</summary>
    public bool OwnsHeartbeat
    {
        get
        {
            lock (_gate)
            {
                return _ownerId is not null;
            }
        }
    }

    /// <summary>Запускает таймер обновления heartbeat (15 с) на UI-очереди.</summary>
    public void Initialize(DispatcherQueue? dispatcherQueue)
    {
        if (dispatcherQueue is null || _disposed)
        {
            return;
        }

        lock (_gate)
        {
            if (_timer is not null)
            {
                return;
            }

            _timer = dispatcherQueue.CreateTimer();
            _timer.Interval = HeartbeatInterval;
            _timer.Tick += (_, _) => RefreshHeartbeatInBackground();
            _timer.Start();
        }
    }

    /// <summary>
    /// Оценка старта + становление владельцем heartbeat. Никогда не бросает.
    /// </summary>
    public StartupAssessment AssessStartupAndBeginTracking()
    {
        try
        {
            var evaluation = HeartbeatStore.Evaluate(
                _heartbeatPath, ProcessIdentityInterop.IsHeartbeatOwnerAlive);

            var streak = RecoveryStateStore.Load(_recoveryPath).ConsecutiveUncleanStarts;

            if (evaluation.Health == HeartbeatHealth.PossiblyUnclean)
            {
                streak = RecoveryStateStore
                    .RegisterUncleanStart(_recoveryPath, DateTime.UtcNow)
                    .ConsecutiveUncleanStarts;
            }

            var hasSession = SessionStateStore.Load(_sessionPath) is not null;
            var safeModeRequested = Environment.GetCommandLineArgs()
                .Any(arg => string.Equals(arg, "--safe-mode", StringComparison.OrdinalIgnoreCase));

            var assessment = StartupDecision.Decide(
                evaluation.Health, streak, hasSession, safeModeRequested);

            LastAssessment = assessment;
            SetSafeModeActive(assessment.SafeMode);

            // Владение heartbeat берём и в safe mode: следующий старт не должен
            // принять текущий (уже контролируемый) запуск за аварию.
            if (evaluation.CanOwnHeartbeat)
            {
                BeginOwnership();
            }

            return assessment;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Recovery] assess failed: {ex.Message}");

            // Сбой recovery-логики не блокирует запуск: обычное поведение 8.2.
            var fallback = new StartupAssessment(
                HeartbeatHealth.FirstRun, 0,
                HasSession: false, SafeMode: false,
                Dialog: RecoveryDialogKind.None,
                ApplySessionAutomatically: true);
            LastAssessment = fallback;
            return fallback;
        }
    }

    /// <summary>
    /// Штатный выход: cleanExit=true (только владелец) + сброс счётчика аварий.
    /// Второй экземпляр не владеет heartbeat и НЕ сбрасывает глобальный счётчик
    /// (иначе чужой чистый выход мог бы замаскировать реальный краш-цикл).
    /// Идемпотентно; вызывается из Closed и SessionEnding.
    /// </summary>
    public void MarkCleanExit()
    {
        string? owner;
        lock (_gate)
        {
            if (_cleanExitMarked)
            {
                return;
            }

            _cleanExitMarked = true;
            owner = _ownerId;

            try
            {
                _timer?.Stop();
            }
            catch (Exception)
            {
            }
        }

        if (owner is null)
        {
            return; // не владелец — чужой heartbeat и счётчик не трогаем
        }

        try
        {
            HeartbeatStore.TryMarkCleanExit(_heartbeatPath, owner);
            RecoveryStateStore.RegisterCleanExit(_recoveryPath);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[Recovery] clean-exit mark failed: {ex.Message}");
        }
    }

    private void BeginOwnership()
    {
        var ownerId = Guid.NewGuid().ToString("N");

        DateTime startedUtc;
        try
        {
            startedUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime();
        }
        catch (Exception)
        {
            startedUtc = DateTime.UtcNow;
        }

        var exePath = Environment.ProcessPath ?? string.Empty;
        var heartbeat = HeartbeatStore.Create(
            ownerId, Environment.ProcessId, exePath, startedUtc, DateTime.UtcNow);

        HeartbeatStore.BeginOwnership(_heartbeatPath, heartbeat);

        lock (_gate)
        {
            _ownerId = ownerId;
        }
    }

    /// <summary>Запись heartbeat вне UI-потока (диск никогда не тормозит интерфейс).</summary>
    private void RefreshHeartbeatInBackground()
    {
        string? owner;
        lock (_gate)
        {
            owner = _ownerId;
            if (owner is null || _cleanExitMarked || _disposed)
            {
                return;
            }
        }

        _ = System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                HeartbeatStore.TryUpdateLastSeen(_heartbeatPath, owner, DateTime.UtcNow);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Recovery] heartbeat tick failed: {ex.Message}");
            }
        });
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            try
            {
                _timer?.Stop();
            }
            catch (Exception)
            {
            }

            _timer = null;
        }
    }
}
