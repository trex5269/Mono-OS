using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>
/// Сессия встроенных приложений Mono (Stage 10.1): какие приложения открыты
/// (страница в оболочке), какое активно и какие свёрнуты (Stage 11.2). Нужна
/// доку, переключателю окон и заголовку окна приложения. Чистая логика —
/// полностью тестируемая.
///
/// Встроенное приложение — не отдельное окно Windows, а страница оболочки,
/// поэтому Win32-монитор окон их не видит; этот сервис восполняет данные.
///
/// «Свёрнуто» здесь означает: страница убрана с экрана, но приложение
/// остаётся ОТКРЫТЫМ (в Dock горит индикатор). Это принципиально отличается
/// от «закрыто»: закрытие освобождает ресурсы страницы, сворачивание — нет.
/// </summary>
public sealed class MonoAppSession
{
    private readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _minimized = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Id активного приложения; null — открыт рабочий стол/Файлы/Настройки.</summary>
    public string? ActiveAppId { get; private set; }

    /// <summary>Открытые приложения (порядок первого открытия).</summary>
    public IReadOnlyList<string> OpenApps => _open.ToList();

    /// <summary>Открытые, но свёрнутые приложения.</summary>
    public IReadOnlyList<string> MinimizedApps => _minimized.ToList();

    /// <summary>Активное приложение или null.</summary>
    public MonoAppDefinition? ActiveApp
        => MonoAppCatalog.Find(ActiveAppId);

    /// <summary>Приложение открыто (страница посещалась и не закрыта).</summary>
    public bool IsOpen(string? appId)
        => appId is not null && _open.Contains(appId);

    /// <summary>Приложение открыто, но убрано с экрана в Dock.</summary>
    public bool IsMinimized(string? appId)
        => appId is not null && _minimized.Contains(appId);

    /// <summary>Состояние изменилось (для пересборки дока/свитчера).</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Приложение открыто/активировано. Возвращает true, если состояние
    /// действительно изменилось (чтобы не пересобирать UI зря).
    ///
    /// Активация автоматически снимает «свёрнуто»: приложение снова на экране.
    /// </summary>
    public bool Activate(string? appId)
    {
        var changed = false;

        if (appId is not null && _open.Add(appId))
        {
            changed = true;
        }

        if (appId is not null && _minimized.Remove(appId))
        {
            changed = true;
        }

        if (!string.Equals(ActiveAppId, appId, StringComparison.OrdinalIgnoreCase))
        {
            ActiveAppId = appId;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <summary>
    /// Свернуть открытое приложение: страница уходит с экрана, приложение
    /// остаётся открытым. Окно оболочки не трогается — Mono продолжает
    /// работать, а в Dock у приложения остаётся индикатор.
    /// </summary>
    public bool Minimize(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId) || !_open.Contains(appId))
        {
            return false;
        }

        var changed = _minimized.Add(appId);

        if (string.Equals(ActiveAppId, appId, StringComparison.OrdinalIgnoreCase))
        {
            ActiveAppId = null;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <summary>Приложение закрыто (пользователь нажал «Закрыть»).</summary>
    public bool Close(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return false;
        }

        var changed = _open.Remove(appId);
        changed |= _minimized.Remove(appId);

        if (string.Equals(ActiveAppId, appId, StringComparison.OrdinalIgnoreCase))
        {
            ActiveAppId = null;
            changed = true;
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }

    /// <summary>
    /// Сброс сессии (закрытие оболочки/выход). Открытые приложения
    /// закрываются полностью. Возвращает true, если было что сбрасывать.
    /// </summary>
    public bool CloseAll()
    {
        var changed = _open.Count > 0 || ActiveAppId is not null || _minimized.Count > 0;
        _open.Clear();
        _minimized.Clear();
        ActiveAppId = null;

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }
}
