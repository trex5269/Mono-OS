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
}
