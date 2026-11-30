using System.Collections.Generic;
using System.Linq;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>Каталог встроенных приложений Mono и Dock-сопоставление (Stage 9.2).</summary>
public sealed class MonoAppCatalogTests
{
    [Fact]
    public void Calculator_is_registered_with_stable_id()
    {
        var app = MonoAppCatalog.Find("mono.calculator");

        Assert.NotNull(app);
        Assert.Equal("Калькулятор", app!.Name);
        Assert.False(string.IsNullOrWhiteSpace(app.Glyph));
    }

    [Fact]
    public void Id_lookup_is_case_insensitive()
    {
        Assert.NotNull(MonoAppCatalog.Find("MONO.CALCULATOR"));
        Assert.NotNull(MonoAppCatalog.Find("Mono.Calculator"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("mono.unknown")]
    [InlineData(@"C:\Windows\notepad.exe")]
    public void Unknown_targets_are_not_mono_apps(string? id)
    {
        Assert.Null(MonoAppCatalog.Find(id));
        Assert.False(MonoAppCatalog.IsMonoApp(id));
    }

    [Fact]
    public void All_ids_are_unique_and_nonempty()
    {
        var ids = MonoAppCatalog.All.Select(app => app.Id).ToList();

        Assert.NotEmpty(ids);
        Assert.All(ids, id => Assert.False(string.IsNullOrWhiteSpace(id)));
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(MonoAppCatalog.All, app => Assert.False(string.IsNullOrWhiteSpace(app.Name)));
    }

    /// <summary>Встроенное приложение не сопоставляется с чужими окнами по имени.</summary>
    [Fact]
    public void Built_in_app_never_matches_running_window_by_name()
    {
        Assert.False(DockStripBuilder.MatchesRunning(
            MonoAppCatalog.CalculatorId, windowExePath: string.Empty, windowProcessName: "Калькулятор"));
    }

    /// <summary>Dock: закреплённый калькулятор — чип без окна (открывается страницей).</summary>
    [Fact]
    public void Pinned_built_in_app_yields_launchable_chip_without_window()
    {
        var pinned = new List<PinnedItem>
        {
            new(MonoAppCatalog.CalculatorId, "Калькулятор", string.Empty),
        };

        var strip = DockStripBuilder.Build(pinned, [], foregroundKey: 0);

        var chip = Assert.Single(strip);
        Assert.Null(chip.WindowKey);
        Assert.True(chip.IsPinned);
        Assert.False(chip.IsRunning);
    }

    /// <summary>Обычные приложения продолжают сопоставляться с окнами (регрессия).</summary>
    [Fact]
    public void Regular_app_still_matches_window_by_process_name()
    {
        Assert.True(DockStripBuilder.MatchesRunning(
            @"C:\Windows\notepad.exe", @"C:\Windows\System32\notepad.exe", "notepad"));
    }

    // ================== Состояние чипа в доке (Stage 10.3) ==================

    /// <summary>Закреплённое приложение открыто в оболочке — чип «запущен».</summary>
    [Fact]
    public void Pinned_app_marks_running_when_its_page_is_open()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);

        var strip = DockStripBuilder.Build(
            new List<PinnedItem> { new(MonoAppCatalog.CalculatorId, "Калькулятор", "") },
            [], foregroundKey: 0, appSession: session);

        var chip = Assert.Single(strip);
        Assert.True(chip.IsRunning);
        Assert.True(chip.IsActive);
        Assert.Equal(1, chip.WindowCount);
    }

    /// <summary>Приложение открыто, но активно другое — чип не активен.</summary>
    [Fact]
    public void Open_app_is_not_active_when_another_app_is_foreground()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);

        var strip = DockStripBuilder.Build(
            new List<PinnedItem>
            {
                new(MonoAppCatalog.CalculatorId, "Калькулятор", ""),
                new(MonoAppCatalog.NotesId, "Заметки", ""),
            },
            [], foregroundKey: 0, appSession: session);

        var calc = strip.Single(s => s.LaunchPath == MonoAppCatalog.CalculatorId);
        var notes = strip.Single(s => s.LaunchPath == MonoAppCatalog.NotesId);

        Assert.True(calc.IsRunning);
        Assert.False(calc.IsActive);
        Assert.True(notes.IsRunning);
        Assert.True(notes.IsActive);
    }

    /// <summary>Приложение закрыли — чип больше не «запущен», но закрепление осталось.</summary>
    [Fact]
    public void Closed_app_chip_is_pinned_but_not_running()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Close(MonoAppCatalog.CalculatorId);

        var strip = DockStripBuilder.Build(
            new List<PinnedItem> { new(MonoAppCatalog.CalculatorId, "Калькулятор", "") },
            [], foregroundKey: 0, appSession: session);

        var chip = Assert.Single(strip);
        Assert.True(chip.IsPinned);
        Assert.False(chip.IsRunning);
        Assert.False(chip.IsActive);
    }

    /// <summary>Без сессии док строится как раньше (обратная совместимость).</summary>
    [Fact]
    public void Dock_builds_without_session()
    {
        var strip = DockStripBuilder.Build(
            new List<PinnedItem> { new(MonoAppCatalog.CalculatorId, "Калькулятор", "") },
            [], foregroundKey: 0);

        var chip = Assert.Single(strip);
        Assert.False(chip.IsRunning);
    }

    // ================== Открытые, но не закреплённые приложения (Stage 11.2) ==================

    /// <summary>
    /// Приложение открыто, но не закреплено — оно обязано появиться в доке.
    /// Иначе свёрнутое приложение исчезает бесследно: Win32-монитор страницы
    /// оболочки не видит, вернуть его из панели было бы нечем.
    /// </summary>
    [Fact]
    public void Open_unpinned_app_is_appended_to_strip()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);

        var strip = DockStripBuilder.Build([], [], foregroundKey: 0, appSession: session);

        var chip = Assert.Single(strip);
        Assert.Equal(MonoAppCatalog.BrowserId, chip.LaunchPath);
        Assert.Equal("Mono Web", chip.Name);
        Assert.False(chip.IsPinned);
        Assert.True(chip.IsRunning);
        Assert.True(chip.IsActive);
        Assert.Null(chip.WindowKey);
    }

    /// <summary>
    /// Stage 13.4: имя встроенного приложения в доке берётся из каталога,
    /// а не из хранилища закреплений. Иначе старое закрепление «Браузер»
    /// навсегда перекрывало новое имя Mono Web.
    /// </summary>
    [Fact]
    public void Pinned_builtin_app_uses_catalog_name_not_stored_one()
    {
        var strip = DockStripBuilder.Build(
            new List<PinnedItem>
            {
                new(MonoAppCatalog.BrowserId, "Браузер", ""), // имя старой версии
            },
            [],
            foregroundKey: 0);

        var chip = Assert.Single(strip);
        Assert.Equal("Mono Web", chip.Name);
        Assert.True(chip.IsPinned);
    }

    /// <summary>Свёрнутое приложение остаётся в доке, но не помечено активным.</summary>
    [Fact]
    public void Minimized_unpinned_app_stays_in_strip_but_not_active()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.BrowserId);
        session.Minimize(MonoAppCatalog.BrowserId);

        var strip = DockStripBuilder.Build([], [], foregroundKey: 0, appSession: session);

        var chip = Assert.Single(strip);
        Assert.True(chip.IsRunning);
        Assert.False(chip.IsActive);
    }

    /// <summary>Закреплённое приложение не дублируется во второй секции.</summary>
    [Fact]
    public void Pinned_open_app_is_not_duplicated()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.NotesId);

        var strip = DockStripBuilder.Build(
            new List<PinnedItem> { new(MonoAppCatalog.NotesId, "Заметки", "") },
            [], foregroundKey: 0, appSession: session);

        var chip = Assert.Single(strip);
        Assert.True(chip.IsPinned);
        Assert.True(chip.IsRunning);
    }

    /// <summary>Несколько открытых незакреплённых приложений — все в доке.</summary>
    [Fact]
    public void All_open_unpinned_apps_appear()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Activate(MonoAppCatalog.NotesId);
        session.Activate(MonoAppCatalog.BrowserId);

        var strip = DockStripBuilder.Build([], [], foregroundKey: 0, appSession: session);

        Assert.Equal(3, strip.Count);
        Assert.All(strip, chip => Assert.True(chip.IsRunning));
        Assert.Single(strip, chip => chip.IsActive);
        Assert.Equal(MonoAppCatalog.BrowserId, strip.Single(chip => chip.IsActive).LaunchPath);
    }

    /// <summary>Закрытое приложение исчезает из дока (ресурсы освобождены).</summary>
    [Fact]
    public void Closed_unpinned_app_disappears_from_strip()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);
        session.Close(MonoAppCatalog.CalculatorId);

        var strip = DockStripBuilder.Build([], [], foregroundKey: 0, appSession: session);

        Assert.Empty(strip);
    }

    /// <summary>Открытие приложения не должно подмешиваться к чужим окнам.</summary>
    [Fact]
    public void Unpinned_mono_app_comes_before_windows()
    {
        var session = new MonoAppSession();
        session.Activate(MonoAppCatalog.CalculatorId);

        var windows = new List<WindowInfo>
        {
            new(new System.IntPtr(0x1234), "Блокнот", "notepad",
                string.Empty, @"C:\Windows\notepad.exe", string.Empty),
        };

        var strip = DockStripBuilder.Build([], windows, foregroundKey: 0, appSession: session);

        Assert.Equal(MonoAppCatalog.CalculatorId, strip[0].LaunchPath);
        Assert.Single(strip, chip => chip.WindowKey is not null);
    }
}
