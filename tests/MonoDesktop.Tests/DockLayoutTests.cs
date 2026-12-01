using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Положение Dock (Stage 13.2): ориентация, зоны показа у всех четырёх
/// краёв, направление выезда и резервирование рабочей области.
/// </summary>
public sealed class DockLayoutTests
{
    private const double Width = 1920;
    private const double Height = 1080;

    [Theory]
    [InlineData(0, 126)]
    [InlineData(1, 188)]
    [InlineData(12, 870)]
    public void App_strip_fits_visible_app_count(int apps, double expected)
        => Assert.Equal(expected, DockLayout.AppStripExtent(apps));

    // ================== Ориентация ==================

    [Theory]
    [InlineData(DockPosition.Bottom, true)]
    [InlineData(DockPosition.Top, true)]
    [InlineData(DockPosition.Left, false)]
    [InlineData(DockPosition.Right, false)]
    public void Horizontal_only_for_top_and_bottom(DockPosition position, bool expected)
        => Assert.Equal(expected, DockLayout.IsHorizontal(position));

    // ================== Направление выезда ==================

    /// <summary>Снизу/справа панель уходит в положительном направлении оси.</summary>
    [Theory]
    [InlineData(DockPosition.Bottom, true)]
    [InlineData(DockPosition.Right, true)]
    [InlineData(DockPosition.Top, false)]
    [InlineData(DockPosition.Left, false)]
    public void Edge_direction_matches_edge(DockPosition position, bool expected)
        => Assert.Equal(expected, DockLayout.IsPositiveEdgeDirection(position));

    /// <summary>Скрытая панель уходит ровно на свою толщину плюс запас.</summary>
    [Theory]
    [InlineData(DockPosition.Bottom, 52)]
    [InlineData(DockPosition.Top, 52)]
    [InlineData(DockPosition.Left, 60)]
    [InlineData(DockPosition.Right, 60)]
    public void Hidden_translation_is_thickness_plus_offset(DockPosition position, double thickness)
    {
        var actual = DockLayout.HiddenTranslation(position, thickness);

        Assert.Equal(thickness + DockLayout.HiddenOffset, actual);
        Assert.True(actual > thickness); // панель не «подглядывает» из-за края
    }

    /// <summary>Отрицательная/нулевая толщина не даёт отрицательного сдвига.</summary>
    [Theory]
    [InlineData(-10)]
    [InlineData(0)]
    public void Hidden_translation_never_negative(double thickness)
        => Assert.True(DockLayout.HiddenTranslation(DockPosition.Bottom, thickness) >= 0);

    // ================== Зона показа: каждый край ==================

    [Fact]
    public void Bottom_reveals_only_at_bottom_edge()
    {
        Assert.True(DockLayout.IsInRevealBand(
            DockPosition.Bottom, 960, Height - 2, Width, Height, 52, dockVisible: false));
        Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Bottom, 960, 2, Width, Height, 52, dockVisible: false));
    }

    [Fact]
    public void Top_reveals_only_at_top_edge()
    {
        Assert.True(DockLayout.IsInRevealBand(
            DockPosition.Top, 960, 2, Width, Height, 52, dockVisible: false));
        Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Top, 960, Height - 2, Width, Height, 52, dockVisible: false));
    }

    [Fact]
    public void Left_reveals_only_at_left_edge()
    {
        Assert.True(DockLayout.IsInRevealBand(
            DockPosition.Left, 2, 540, Width, Height, 60, dockVisible: false));
        Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Left, Width - 2, 540, Width, Height, 60, dockVisible: false));
    }

    [Fact]
    public void Right_reveals_only_at_right_edge()
    {
        Assert.True(DockLayout.IsInRevealBand(
            DockPosition.Right, Width - 2, 540, Width, Height, 60, dockVisible: false));
        Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Right, 2, 540, Width, Height, 60, dockVisible: false));
    }

    /// <summary>
    /// Видимый Dock расширяет зону до своей толщины: иначе он прятался бы
    /// из-под курсора, стоящего на его же кнопках.
    /// </summary>
    [Fact]
    public void Visible_dock_extends_band_to_own_thickness()
    {
        // Курсор на 40 DIP от низа: при скрытом Dock (полоска 6) — не кромка,
        // при видимом (толщина 52) — ещё внутри панели.
        Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Bottom, 960, Height - 40, Width, Height, 52, dockVisible: false));
        Assert.True(DockLayout.IsInRevealBand(
            DockPosition.Bottom, 960, Height - 40, Width, Height, 52, dockVisible: true));
    }

    /// <summary>Правый/левый край меряют ширину, а не высоту.</summary>
    [Fact]
    public void Vertical_positions_use_horizontal_axis()
    {
        Assert.True(DockLayout.IsInRevealBand(
            DockPosition.Right, Width - 40, 540, Width, Height, 60, dockVisible: true));
        Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Right, Width - 40, 540, Width, Height, 60, dockVisible: false));
    }

    // ================== Защита от некорректной геометрии ==================

    [Theory]
    [InlineData(0, 1080)]
    [InlineData(1920, 0)]
    [InlineData(0, 0)]
    [InlineData(-100, 1080)]
    public void Invalid_viewport_never_reveals(double width, double height)
        => Assert.False(DockLayout.IsInRevealBand(
            DockPosition.Bottom, 0, 0, width, height, 52, dockVisible: false));

    // ================== Резервирование рабочей области ==================

    /// <summary>
    /// Место резервируется только в закреплённом режиме: поверх приложения
    /// страница получает всю площадь (Stage 11.3, сохранено в 13.2).
    /// </summary>
    [Theory]
    [InlineData(true, 52, 52)]
    [InlineData(false, 52, 0)]
    [InlineData(true, 0, 0)]
    [InlineData(true, -5, 0)]
    public void Reserved_thickness_follows_reserve_flag(
        bool reserve, double thickness, double expected)
        => Assert.Equal(expected, DockLayout.ReservedThickness(reserve, thickness));

    /// <summary>Отступ капсулы от края: вертикальная панель чуть плотнее.</summary>
    [Theory]
    [InlineData(DockPosition.Bottom)]
    [InlineData(DockPosition.Top)]
    [InlineData(DockPosition.Left)]
    [InlineData(DockPosition.Right)]
    public void Margin_is_positive_and_stable(DockPosition position)
    {
        var margin = DockLayout.Margin(position);

        Assert.True(margin > 0);
        Assert.True(margin <= 16);
    }
}
