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
}
