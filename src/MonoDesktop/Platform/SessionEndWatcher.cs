using System;
using Microsoft.Win32;

namespace MonoDesktop.Platform;

/// <summary>
/// Наблюдение за завершением сеанса Windows (выключение/перезагрузка/выход):
/// Microsoft.Win32.SystemEvents.SessionEnding. Message-only окно Mono НЕ получает
/// широковещательные WM_ENDSESSION (HWND_MESSAGE вне рассылки top-level окон),
/// поэтому SystemEvents — корректный канал.
///
/// Контракт (решения владельца Stage 8.2): колбэк выполняется синхронно,
/// НЕ обращается к UI, НЕ ждёт файловые операции и НЕ показывает диалогов —
/// бюджет Windows на завершение ~5 с, запись session.json ≪ 1 с.
/// Деградация: если SystemEvents недоступен (политика/софт) — watcher не
/// создаётся, штатное закрытие Mono продолжает сохранять сессию в Closed.
/// </summary>
public sealed class SessionEndWatcher : IDisposable
{
    private readonly Action _onSessionEnding;
    private bool _disposed;

    private SessionEndWatcher(Action onSessionEnding) => _onSessionEnding = onSessionEnding;

    /// <summary>Создаёт watcher; null — SystemEvents недоступен (безопасная деградация).</summary>
    public static SessionEndWatcher? TryCreate(Action onSessionEnding)
    {
        ArgumentNullException.ThrowIfNull(onSessionEnding);

        try
        {
            var watcher = new SessionEndWatcher(onSessionEnding);
            SystemEvents.SessionEnding += watcher.OnSessionEnding;
            return watcher;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void OnSessionEnding(object? sender, SessionEndingEventArgs e)
    {
        try
        {
            _onSessionEnding();
        }
        catch (Exception)
        {
            // Сбой сохранения сессии не должен мешать завершению Windows.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            SystemEvents.SessionEnding -= OnSessionEnding;
        }
        catch (Exception)
        {
        }
    }
}
