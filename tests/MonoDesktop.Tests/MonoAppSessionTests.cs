using System;
using System.Linq;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>Сессия встроенных приложений (Stage 10.1): открытие/закрытие/активность.</summary>
public sealed class MonoAppSessionTests
{
    [Fact]
    public void New_session_is_empty()
    {
        var session = new MonoAppSession();

        Assert.Empty(session.OpenApps);
        Assert.Null(session.ActiveAppId);
        Assert.Null(session.ActiveApp);
    }

    [Fact]
    public void Activate_opens_app_and_marks_it_active()
    {
        var session = new MonoAppSession();

        var changed = session.Activate(MonoAppCatalog.CalculatorId);

        Assert.True(changed);
        Assert.True(session.IsOpen(MonoAppCatalog.CalculatorId));
        Assert.Equal(MonoAppCatalog.CalculatorId, session.ActiveAppId);
        Assert.Equal("Калькулятор", session.ActiveApp!.Name);
    }

    [Fact]
    public void Activate_keeps_previously_opened_apps()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);

        Assert.Equal(2, session.OpenApps.Count);
        Assert.True(session.IsOpen(MonoAppCatalog.CalculatorId));
        Assert.True(session.IsOpen(MonoAppCatalog.NotesId));
        Assert.Equal(MonoAppCatalog.NotesId, session.ActiveAppId);
    }

    [Fact]
    public void Repeated_activate_reports_no_change()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);

        Assert.False(session.Activate(MonoAppCatalog.BrowserId));
    }

    [Fact]
    public void Activate_null_means_no_active_app_but_keeps_open_ones()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);

        session.Activate(null);

        Assert.Null(session.ActiveAppId);
        Assert.Single(session.OpenApps); // приложение осталось открытым (в доке)
    }

    [Fact]
    public void Close_removes_app_and_clears_active()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);

        var changed = session.Close(MonoAppCatalog.CalculatorId);

        Assert.True(changed);
        Assert.Empty(session.OpenApps);
        Assert.Null(session.ActiveAppId);
    }

    [Fact]
    public void Close_unknown_app_reports_no_change()
    {
        var session = new MonoAppSession();
        Assert.False(session.Close("mono.unknown"));
        Assert.False(session.Close(string.Empty));
    }

    [Fact]
    public void CloseAll_clears_everything()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);

        Assert.True(session.CloseAll());
        Assert.Empty(session.OpenApps);
        Assert.Null(session.ActiveAppId);
    }

    [Fact]
    public void CloseAll_on_empty_session_reports_no_change()
    {
        var session = new MonoAppSession();
        Assert.False(session.CloseAll());
    }

    [Fact]
    public void Changed_event_fires_only_on_real_changes()
    {
        var session = new MonoAppSession();
        var fired = 0;
        session.Changed += (_, _) => fired++;

        session.Activate(MonoAppCatalog.CalculatorId); // +1
        session.Activate(MonoAppCatalog.CalculatorId); // без изменений
        session.Activate(MonoAppCatalog.NotesId);      // +1
        session.CloseAll();                            // +1

        Assert.Equal(3, fired);
    }

    [Fact]
    public void App_ids_are_case_insensitive()
    {
        var session = new MonoAppSession();
        session.Activate("MONO.CALCULATOR");

        Assert.True(session.IsOpen(MonoAppCatalog.CalculatorId));
        Assert.Equal(MonoAppCatalog.CalculatorId, session.ActiveApp!.Id);
    }

    /// <summary>Все встроенные приложения из каталога могут быть открыты.</summary>
    [Fact]
    public void Every_catalog_app_can_be_opened()
    {
        var session = new MonoAppSession();

        foreach (var app in MonoAppCatalog.All)
        {
            session.Activate(app.Id);
        }

        Assert.Equal(MonoAppCatalog.All.Count, session.OpenApps.Count);
    }

    // ================== Сворачивание приложения (Stage 11.2) ==================

    /// <summary>
    /// Дефект «Свернуть сворачивает всю Mono»: минимизация приложения должна
    /// убирать его с экрана, но оставлять ОТКРЫТЫМ в сессии — иначе из дока
    /// его не вернуть.
    /// </summary>
    [Fact]
    public void Minimize_keeps_app_open_and_clears_active()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);

        var changed = session.Minimize(MonoAppCatalog.BrowserId);

        Assert.True(changed);
        Assert.True(session.IsOpen(MonoAppCatalog.BrowserId));
        Assert.True(session.IsMinimized(MonoAppCatalog.BrowserId));
        Assert.Null(session.ActiveAppId);
        Assert.Single(session.OpenApps);
    }

    [Fact]
    public void Minimize_raises_changed_event()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.NotesId);
        var fired = 0;
        session.Changed += (_, _) => fired++;

        session.Minimize(MonoAppCatalog.NotesId);

        Assert.Equal(1, fired);
    }

    [Fact]
    public void Minimize_unknown_app_is_ignored()
    {
        var session = new MonoAppSession();

        Assert.False(session.Minimize(MonoAppCatalog.CalculatorId));
        Assert.False(session.Minimize("mono.unknown"));
        Assert.False(session.Minimize(string.Empty));
    }

    /// <summary>Повторная минимизация не должна дёргать док лишний раз.</summary>
    [Fact]
    public void Minimize_twice_reports_no_second_change()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Minimize(MonoAppCatalog.CalculatorId);

        Assert.False(session.Minimize(MonoAppCatalog.CalculatorId));
    }

    /// <summary>Активация свёрнутого приложения возвращает его на экран.</summary>
    [Fact]
    public void Activate_clears_minimized_state()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);
        session.Minimize(MonoAppCatalog.BrowserId);

        session.Activate(MonoAppCatalog.BrowserId);

        Assert.False(session.IsMinimized(MonoAppCatalog.BrowserId));
        Assert.Equal(MonoAppCatalog.BrowserId, session.ActiveAppId);
    }

    /// <summary>Свёрнутые приложения перечислены отдельно — док рисует их индикатором.</summary>
    [Fact]
    public void MinimizedApps_lists_only_minimized_ones()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);
        session.Activate(MonoAppCatalog.BrowserId);
        session.Minimize(MonoAppCatalog.NotesId);

        Assert.Equal(new[] { MonoAppCatalog.NotesId }, session.MinimizedApps);
        Assert.Equal(3, session.OpenApps.Count);
    }

    [Fact]
    public void Close_of_minimized_app_removes_it_completely()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);
        session.Minimize(MonoAppCatalog.BrowserId);

        Assert.True(session.Close(MonoAppCatalog.BrowserId));
        Assert.Empty(session.OpenApps);
        Assert.Empty(session.MinimizedApps);
    }

    [Fact]
    public void CloseAll_clears_minimized_state_too()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);
        session.Minimize(MonoAppCatalog.BrowserId);

        Assert.True(session.CloseAll());
        Assert.Empty(session.MinimizedApps);
    }

    // ================== Детерминированный порядок (Stage 12.3) ==================

    /// <summary>
    /// Дефект «порядок приложений в Dock меняется после Close/Reopen»:
    /// документация обещала порядок первого открытия, а HashSet его не хранил.
    /// </summary>
    [Fact]
    public void OpenApps_preserve_first_open_order()
    {
        var session = new MonoAppSession();

        session.Activate(MonoAppCatalog.BrowserId);
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);

        Assert.Equal(
            new[] { MonoAppCatalog.BrowserId, MonoAppCatalog.CalculatorId, MonoAppCatalog.NotesId },
            session.OpenApps);
    }

    /// <summary>Повторная активация не переставляет приложение в доке.</summary>
    [Fact]
    public void Reopening_open_app_keeps_its_position()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);

        session.Activate(MonoAppCatalog.CalculatorId); // повторное открытие

        Assert.Equal(
            new[] { MonoAppCatalog.CalculatorId, MonoAppCatalog.NotesId },
            session.OpenApps);
    }

    /// <summary>После закрытия и повторного открытия приложение встаёт в конец.</summary>
    [Fact]
    public void Reopen_after_close_appends_to_end()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);
        session.Close(MonoAppCatalog.CalculatorId);

        session.Activate(MonoAppCatalog.CalculatorId);

        Assert.Equal(
            new[] { MonoAppCatalog.NotesId, MonoAppCatalog.CalculatorId },
            session.OpenApps);
    }

    /// <summary>Порядок свёрнутых приложений также детерминирован.</summary>
    [Fact]
    public void MinimizedApps_follow_open_order()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.NotesId);
        session.Activate(MonoAppCatalog.CalculatorId);

        session.Minimize(MonoAppCatalog.CalculatorId);
        session.Minimize(MonoAppCatalog.NotesId);

        // Порядок — по открытию, а не по порядку сворачивания.
        Assert.Equal(
            new[] { MonoAppCatalog.NotesId, MonoAppCatalog.CalculatorId },
            session.MinimizedApps);
    }

    /// <summary>Регистр по-прежнему не значим (поведение HashSet сохранено).</summary>
    [Fact]
    public void Ordered_session_stays_case_insensitive()
    {
        var session = new MonoAppSession();
        session.Activate("MONO.CALCULATOR");
        session.Activate(MonoAppCatalog.CalculatorId);

        Assert.Single(session.OpenApps);
    }

    /// <summary>Удаление по Id освобождает место для повторного открытия.</summary>
    [Fact]
    public void Close_removes_all_case_variants()
    {
        var session = new MonoAppSession();
        session.Activate("MONO.CALCULATOR");

        Assert.True(session.Close(MonoAppCatalog.CalculatorId));
        Assert.Empty(session.OpenApps);
    }

    /// <summary>
    /// Уход на рабочий стол (Activate(null)) НЕ закрывает приложения: они
    /// остаются в доке. Раньше здесь вызывался CloseAll — открытые приложения
    /// исчезали, и восстановить их было невозможно.
    /// </summary>
    [Fact]
    public void Activate_null_keeps_minimized_apps_in_session()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);
        session.Minimize(MonoAppCatalog.BrowserId);

        session.Activate(null);

        Assert.True(session.IsOpen(MonoAppCatalog.BrowserId));
        Assert.True(session.IsMinimized(MonoAppCatalog.BrowserId));
        Assert.Null(session.ActiveAppId);
    }
}
