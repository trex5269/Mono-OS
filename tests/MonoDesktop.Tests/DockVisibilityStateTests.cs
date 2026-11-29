using System;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Автоскрытие Dock (Stage 11.3).
///
/// Дефект: панель стояла во второй строке Grid и всегда отнимала высоту у
/// приложений — «Dock никогда не скрывается». Новая логика: на рабочем столе
/// панель закреплена, при работе с приложением скрывается и выезжает при
/// наведении на нижнюю кромку, после ухода прячется с задержкой.
/// </summary>
public sealed class DockVisibilityStateTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Desktop_keeps_dock_visible()
    {
        var state = new DockVisibilityState();

        Assert.True(state.Visibility);
        Assert.Equal(DockRevealReason.Desktop, state.Reason);
        Assert.True(state.ReservesLayoutSpace);
    }

    [Fact]
    public void App_open_hides_dock_when_pointer_is_away()
    {
        var state = new DockVisibilityState { AppOpen = true };

        Assert.False(state.Visibility);
        Assert.Equal(DockRevealReason.Hidden, state.Reason);
        Assert.False(state.ReservesLayoutSpace);
    }

    [Fact]
    public void Pointer_at_edge_reveals_dock_over_app()
    {
        var state = new DockVisibilityState { AppOpen = true };

        state.PointerAtEdge = true;

        Assert.True(state.Visibility);
        Assert.Equal(DockRevealReason.Hover, state.Reason);

        // Панель показана поверх приложения — место под неё не резервируется.
        Assert.False(state.ReservesLayoutSpace);
    }

    [Fact]
    public void Pointer_leaving_starts_delay_before_hiding()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };

        state.PointerAtEdge = false;

        // Сразу после ухода панель ещё видна — иначе она мигала бы на границе.
        Assert.True(state.Visibility);

        // Первый тик только запускает отсчёт, панель не исчезает.
        Assert.False(state.Tick(T0));
        Assert.True(state.Visibility);

        // По истечении задержки панель уезжает.
        Assert.True(state.Tick(T0.AddMilliseconds(DockVisibilityState.HideDelayMs + 1)));
        Assert.False(state.Visibility);
    }

    [Fact]
    public void Dock_hides_only_after_delay_expires()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };
        state.PointerAtEdge = false;

        // Первый тик назначает момент скрытия.
        state.Tick(T0);

        // Задержка ещё не вышла — панель на месте.
        state.Tick(T0.AddMilliseconds(DockVisibilityState.HideDelayMs - 1));
        Assert.True(state.Visibility);

        state.Tick(T0.AddMilliseconds(DockVisibilityState.HideDelayMs + 1));
        Assert.False(state.Visibility);
    }

    [Fact]
    public void Returning_pointer_cancels_pending_hide()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };
        state.PointerAtEdge = false;
        state.Tick(T0);

        state.PointerAtEdge = true;
        state.Tick(T0.AddSeconds(5));

        Assert.True(state.Visibility);
        Assert.Equal(DockRevealReason.Hover, state.Reason);
    }

    [Fact]
    public void AutoHide_off_keeps_dock_visible_inside_app()
    {
        var state = new DockVisibilityState { AutoHide = false, AppOpen = true };

        Assert.True(state.Visibility);
        Assert.Equal(DockRevealReason.AlwaysVisible, state.Reason);
        Assert.True(state.ReservesLayoutSpace);
    }

    [Fact]
    public void Turning_auto_hide_off_shows_dock_immediately()
    {
        var state = new DockVisibilityState { AppOpen = true };
        Assert.False(state.Visibility);

        state.AutoHide = false;

        Assert.True(state.Visibility);
    }

    [Fact]
    public void Turning_auto_hide_on_hides_dock_inside_app()
    {
        var state = new DockVisibilityState { AutoHide = false, AppOpen = true };
        Assert.True(state.Visibility);

        state.AutoHide = true;

        Assert.False(state.Visibility);
    }

    [Fact]
    public void Returning_to_desktop_shows_dock_without_hover()
    {
        var state = new DockVisibilityState { AppOpen = true };
        Assert.False(state.Visibility);

        state.AppOpen = false;

        Assert.True(state.Visibility);
        Assert.Equal(DockRevealReason.Desktop, state.Reason);
    }

    [Fact]
    public void Overlay_forces_dock_visible()
    {
        var state = new DockVisibilityState { AppOpen = true };
        Assert.False(state.Visibility);

        state.OverlayOpen = true;

        Assert.True(state.Visibility);
        Assert.Equal(DockRevealReason.Overlay, state.Reason);
    }

    [Fact]
    public void Closing_overlay_hides_dock_again()
    {
        var state = new DockVisibilityState { AppOpen = true, OverlayOpen = true };

        state.OverlayOpen = false;

        Assert.False(state.Visibility);
    }

    [Fact]
    public void Overlay_wins_over_edge_pointer()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };

        state.OverlayOpen = true;

        Assert.Equal(DockRevealReason.Overlay, state.Reason);
    }

    [Fact]
    public void Tick_does_nothing_when_pointer_still_at_edge()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };

        Assert.False(state.Tick(T0.AddMinutes(1)));
        Assert.True(state.Visibility);
    }

    [Fact]
    public void Tick_does_nothing_without_app()
    {
        var state = new DockVisibilityState();
        state.PointerAtEdge = true;
        state.PointerAtEdge = false;

        Assert.False(state.Tick(T0.AddMinutes(1)));
        Assert.True(state.Visibility);
    }

    [Fact]
    public void Tick_on_fresh_hidden_state_does_not_raise_change()
    {
        var state = new DockVisibilityState { AppOpen = true };
        var fired = 0;
        state.Changed += (_, _) => fired++;

        // Скрытие уже состоялось при AppOpen; тик без наведения ничего не меняет.
        state.Tick(T0);

        Assert.Equal(0, fired);
    }

    [Fact]
    public void Changed_fires_only_when_reason_changes()
    {
        var state = new DockVisibilityState { AppOpen = true };
        var visibleChanges = 0;
        var reasonChanges = 0;
        state.Changed += (_, _) => visibleChanges++;
        state.ReasonChanged += (_, _) => reasonChanges++;

        state.PointerAtEdge = true;   // Hidden → Hover
        Assert.Equal(1, visibleChanges);
        Assert.Equal(1, reasonChanges);

        state.PointerAtEdge = false;  // остаётся Hover (ждём задержку)
        Assert.Equal(1, visibleChanges);
        Assert.Equal(1, reasonChanges);

        // Overlay меняет причину, но видимость остаётся — анимация не нужна,
        // а пересчёт отступа нужен.
        state.OverlayOpen = true;
        Assert.Equal(1, visibleChanges);
        Assert.Equal(2, reasonChanges);
    }

    /// <summary>
    /// На рабочем столе наведение на кромку ничего не меняет: Dock и так
    /// закреплён и резервирует место. Причина остаётся Desktop — иначе
    /// панель «прыгала» бы в оверлейный режим без повода.
    /// </summary>
    [Fact]
    public void Hover_over_desktop_keeps_desktop_reason()
    {
        var state = new DockVisibilityState();
        Assert.True(state.ReservesLayoutSpace);

        var visibleChanges = 0;
        var reasonChanges = 0;
        state.Changed += (_, _) => visibleChanges++;
        state.ReasonChanged += (_, _) => reasonChanges++;

        state.PointerAtEdge = true;

        Assert.True(state.Visibility);
        Assert.True(state.ReservesLayoutSpace);
        Assert.Equal(DockRevealReason.Desktop, state.Reason);
        Assert.Equal(0, visibleChanges);
        Assert.Equal(0, reasonChanges);
    }

    /// <summary>
    /// Причина меняется без смены видимости: Hover → Overlay. Анимация не
    /// нужна, но UI обязан узнать (пересчёт отступа зависит от причины).
    /// </summary>
    [Fact]
    public void Overlay_reports_reason_change_without_visibility_flip()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };
        Assert.Equal(DockRevealReason.Hover, state.Reason);

        var visibleChanges = 0;
        var reasonChanges = 0;
        state.Changed += (_, _) => visibleChanges++;
        state.ReasonChanged += (_, _) => reasonChanges++;

        state.OverlayOpen = true;

        Assert.Equal(DockRevealReason.Overlay, state.Reason);
        Assert.True(state.Visibility);
        Assert.Equal(0, visibleChanges);
        Assert.Equal(1, reasonChanges);
    }

    /// <summary>Скрытие через задержку — единственный переход Hover → Hidden.</summary>
    [Fact]
    public void Changed_fires_when_delay_expires()
    {
        var state = new DockVisibilityState { AppOpen = true, PointerAtEdge = true };
        state.PointerAtEdge = false;

        var fired = 0;
        state.Changed += (_, _) => fired++;

        state.Tick(T0);                                   // назначает момент
        state.Tick(T0.AddMilliseconds(DockVisibilityState.HideDelayMs + 1));

        Assert.Equal(1, fired);
        Assert.False(state.Visibility);
    }
    // ================== Зона показа у кромки ==================

    [Fact]
    public void Hidden_dock_reveals_only_at_very_bottom()
    {
        // Экран 1000 DIP, панель 56 DIP, скрыта: зона — тонкая полоска 6 DIP.
        Assert.True(DockHitTesting.IsInRevealBand(996, 1000, 56, dockVisible: false));
        Assert.False(DockHitTesting.IsInRevealBand(990, 1000, 56, dockVisible: false));
        Assert.False(DockHitTesting.IsInRevealBand(500, 1000, 56, dockVisible: false));
    }

    [Fact]
    public void Visible_dock_accepts_pointer_over_whole_panel()
    {
        // Когда панель на экране, наведение на любую её кнопку — «у кромки»:
        // иначе панель уезжала бы из-под курсора.
        Assert.True(DockHitTesting.IsInRevealBand(950, 1000, 56, dockVisible: true));
        Assert.True(DockHitTesting.IsInRevealBand(999, 1000, 56, dockVisible: true));
        Assert.False(DockHitTesting.IsInRevealBand(900, 1000, 56, dockVisible: true));
    }

    [Fact]
    public void Zero_viewport_never_reveals()
    {
        Assert.False(DockHitTesting.IsInRevealBand(0, 0, 56, dockVisible: false));
    }
}
