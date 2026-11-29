using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Запуск приложения одним нажатием (Stage 11.1).
///
/// Дефект: нажатие по ярлыку вызывало CapturePointer, из-за чего WinUI не
/// распознавал DoubleTapped (единственный путь запуска), а смещённый на 12 DIP
/// hit-тест промахивался по части ярлыков. Пользователю приходилось жать
/// по пять раз. Теперь жест решается по факту движения: клик — запуск,
/// сдвиг за порог — перенос.
/// </summary>
public sealed class DesktopIconGestureTests
{
    [Fact]
    public void Click_without_movement_launches()
    {
        var gesture = new DesktopIconGesture();

        gesture.Press("mono.calculator", 100, 100);

        Assert.Equal(DesktopGestureOutcome.Launch, gesture.Release());
    }

    [Fact]
    public void Small_jitter_still_launches()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.calculator", 100, 100);

        // Дрожание руки на 3 DIP — это клик, а не перенос.
        gesture.MoveTo(103, 102);

        Assert.False(gesture.IsDragging);
        Assert.Equal(DesktopGestureOutcome.Launch, gesture.Release());
    }

    [Fact]
    public void Movement_past_threshold_becomes_drag()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.notes", 100, 100);

        gesture.MoveTo(100 + DesktopShortcutLayout.CellWidth, 100);

        Assert.True(gesture.IsDragging);
        Assert.Equal(DesktopGestureOutcome.Move, gesture.Release());
    }

    [Fact]
    public void Drag_is_detected_once_and_not_reset_by_returning_to_start()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.browser", 50, 50);
        gesture.MoveTo(80, 50);
        gesture.MoveTo(50, 50);
        gesture.MoveTo(52, 50);

        // Как только жест стал переносом, он им и остаётся: иначе отпускание
        // у исходной точки запускало бы приложение вместо переноса.
        Assert.True(gesture.IsDragging);
        Assert.Equal(DesktopGestureOutcome.Move, gesture.Release());
    }

    [Fact]
    public void Press_outside_icon_does_nothing()
    {
        var gesture = new DesktopIconGesture();

        gesture.Press(null, 10, 10);
        gesture.MoveTo(200, 200);

        Assert.False(gesture.IsDragging);
        Assert.Equal(DesktopGestureOutcome.None, gesture.Release());
    }

    [Fact]
    public void Press_outside_icon_does_not_become_drag()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press(null, 0, 0);

        gesture.MoveTo(500, 500);

        // Пустая область стола не «перетаскивает» ничего.
        Assert.False(gesture.IsDragging);
    }

    [Fact]
    public void State_is_reset_after_release()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.notes", 10, 10);
        gesture.Release();

        Assert.Null(gesture.IconId);
        Assert.False(gesture.IsDragging);
    }

    [Fact]
    public void Second_press_after_drag_starts_clean_click()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.notes", 10, 10);
        gesture.MoveTo(90, 10);
        gesture.Release();

        gesture.Press("mono.notes", 10, 10);

        Assert.False(gesture.IsDragging);
        Assert.Equal(DesktopGestureOutcome.Launch, gesture.Release());
    }

    [Fact]
    public void Cancel_discards_gesture_without_outcome()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.calculator", 10, 10);

        gesture.Cancel();

        Assert.Null(gesture.IconId);
        Assert.Equal(DesktopGestureOutcome.None, gesture.Release());
    }

    [Fact]
    public void Negative_movement_past_threshold_is_also_drag()
    {
        var gesture = new DesktopIconGesture();
        gesture.Press("mono.browser", 300, 300);

        gesture.MoveTo(300, 300 - DesktopShortcutLayout.CellHeight);

        Assert.True(gesture.IsDragging);
    }

    /// <summary>
    /// Hit-тест и рендер ярлыка должны совпадать: раньше ItemsControl имел
    /// Padding=12, а позиции вычислялись от левого края ХОСТА, поэтому
    /// попадание смещалось на 12 DIP и часть нажатий уходила «в молоко».
    /// Теперь отступ заложен только в позицию ярлыка, поэтому проверяем,
    /// что та же точка, что вернул CellToPixels, попадает в HitTest.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 3)]
    [InlineData(1, 0)]
    [InlineData(2, 4)]
    public void HitTest_matches_rendered_position(int column, int row)
    {
        var (left, top) = DesktopShortcutLayout.CellToPixels(column, row);

        // Левый верхний угол и центр плитки — обе точки «на ярлыке».
        Assert.True(DesktopShortcutLayout.HitTest(column, row, left, top));
        Assert.True(DesktopShortcutLayout.HitTest(column, row, left + 50, top + 48));
    }

    [Fact]
    public void HitTest_rejects_gap_between_columns()
    {
        var (left, top) = DesktopShortcutLayout.CellToPixels(0, 0);

        // 100..104 — зазор между плитками: это не ярлык.
        Assert.False(DesktopShortcutLayout.HitTest(0, 0, left + 101, top + 10));
    }

    [Fact]
    public void HitTest_accepts_first_pixel_of_tile()
    {
        var (left, top) = DesktopShortcutLayout.CellToPixels(0, 0);
        Assert.True(DesktopShortcutLayout.HitTest(0, 0, left, top));
    }

    /// <summary>Позиция ярлыка начинается с отступа — как в Windows.</summary>
    [Fact]
    public void First_cell_starts_at_canvas_padding()
    {
        var (left, top) = DesktopShortcutLayout.CellToPixels(0, 0);

        Assert.Equal(DesktopShortcutLayout.CanvasPadding, left);
        Assert.Equal(DesktopShortcutLayout.CanvasPadding, top);
    }
}
