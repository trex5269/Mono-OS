using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>
/// Сессия встроенных приложений Mono (Stage 10.1): какие приложения открыты
/// (страница в оболочке) и какое активно. Нужна доку, переключателю окон и
/// заголовку окна приложения. Чистая логика — полностью тестируемая.
///
/// Встроенное приложение — не отдельное окно Windows, а страница оболочки,
/// поэтому Win32-монитор окон их не видит; этот сервис восполняет данные.
/// </summary>
public sealed class MonoAppSession
{
    private readonly HashSet<string> _open = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Id активного приложения; null — открыт рабочий стол/Файлы/Настройки.</summary>
    public string? ActiveAppId { get; private set; }

    /// <summary>Открытые приложения (порядок первого открытия).</summary>
    public IReadOnlyList<string> OpenApps => _open.ToList();

    /// <summary>Активное приложение или null.</summary>
    public MonoAppDefinition? ActiveApp
        => MonoAppCatalog.Find(ActiveAppId);

    /// <summary>Приложение открыто (страница посещалась и не закрыта).</summary>
    public bool IsOpen(string? appId)
        => appId is not null && _open.Contains(appId);

    /// <summary>Состояние изменилось (для пересборки дока/свитчера).</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Приложение открыто/активировано. Возвращает true, если состояние
    /// действительно изменилось (чтобы не пересобирать UI зря).
    /// </summary>
    public bool Activate(string? appId)
    {
        var changed = false;

        if (appId is not null && _open.Add(appId))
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

    /// <summary>Приложение закрыто (пользователь ушёл на рабочий стол).</summary>
    public bool Close(string appId)
    {
        if (string.IsNullOrWhiteSpace(appId))
        {
            return false;
        }

        var changed = _open.Remove(appId);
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

    /// <summary>Пользователь ушёл на рабочий стол: активного приложения нет, все закрыты.</summary>
    public bool CloseAll()
    {
        var changed = _open.Count > 0 || ActiveAppId is not null;
        _open.Clear();
        ActiveAppId = null;

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return changed;
    }
}
