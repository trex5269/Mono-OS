using System;

namespace MonoDesktop.Core;

/// <summary>Край экрана, к которому прикреплён Dock (Stage 13.1).</summary>
public enum DockPosition
{
    Bottom,
    Top,
    Left,
    Right,
}

/// <summary>
/// Положение Dock: раскладка и зоны показа (Stage 13.1).
///
/// Чистая логика без WinUI — поэтому проверяется тестами. Оболочка передаёт
/// сюда размеры рабочей области и панели, а получает:
///  · ориентацию панели (горизонтальная/вертикальная);
///  · сторону, к которой выравнивается панель;
///  · отступ рабочей области (Dock резервирует место или висит поверх);
///  · точку начала скрытия панели за край;
///  · попадание курсора в зону показа.
///
/// Правило зоны показа одинаково для всех краёв: полоса вдоль кромки
/// толщиной либо в размер самой панели (когда она видна — иначе Dock
/// прятался бы из-под курсора на своих кнопках), либо в тонкую полоску
/// у кромки (когда скрыт — чтобы Dock не выезжал от движения рядом).
/// </summary>
public static class DockLayout
{
    /// <summary>Толщина зоны показа у скрытого Dock (DIP).</summary>
    public const double HiddenRevealBand = 18;

    /// <summary>Смещение скрытой панели за край (DIP) — с запасом на DPI-округления.</summary>
    public const double HiddenOffset = 2;

    public const double AppSlot = 56;
    public const double AppSpacing = 6;
    public const double AppStripInset = 4;

    /// <summary>Два системных ярлыка и фактическое число чипов приложений.</summary>
    public static double AppStripExtent(int appCount)
    {
        const int shortcuts = 2;
        var slots = Math.Max(0, appCount) + (double)shortcuts;
        return slots * AppSlot + (slots - 1) * AppSpacing + 2 * AppStripInset;
    }

    /// <summary>Панель горизонтальная (сверху/снизу) — значки в ряд.</summary>
    public static bool IsHorizontal(DockPosition position)
        => position is DockPosition.Bottom or DockPosition.Top;

    /// <summary>Край панели: снизу/справа скрытая панель уходит вправо-вниз (положительный сдвиг).</summary>
    public static bool IsPositiveEdgeDirection(DockPosition position)
        => position is DockPosition.Bottom or DockPosition.Right;

    /// <summary>
    /// Отступ панели от края окна (поле вокруг стеклянной капсулы).
    /// Вертикальная панель уже, поэтому отступ меньше — визуально одинаковый зазор.
    /// </summary>
    public static double Margin(DockPosition position)
        => IsHorizontal(position) ? 12 : 10;

    /// <summary>
    /// Сдвиг скрытой панели за край: панель целиком уходит на свою толщину.
    /// </summary>
    /// <param name="thickness">Высота (снизу/сверху) или ширина (слева/справа) панели.</param>
    public static double HiddenTranslation(DockPosition position, double thickness)
        => Math.Max(0, thickness) + HiddenOffset;

    /// <summary>
    /// Отступ рабочей области от края, где находится Dock.
    /// Возвращает толщину, которую нужно зарезервировать (0 — панель поверх).
    /// </summary>
    /// <param name="reserve">Панель закреплена (рабочий стол / «всегда виден»).</param>
    /// <param name="thickness">Фактическая толщина панели.</param>
    public static double ReservedThickness(bool reserve, double thickness)
        => reserve ? Math.Max(0, thickness) : 0;

    /// <summary>
    /// Попадает ли точка в зону показа у соответствующего края.
    /// </summary>
    /// <param name="position">Край Dock.</param>
    /// <param name="x">Координата X курсора (DIP, от левого верха окна).</param>
    /// <param name="y">Координата Y курсора (DIP).</param>
    /// <param name="viewportWidth">Ширина рабочей области (DIP).</param>
    /// <param name="viewportHeight">Высота рабочей области (DIP).</param>
    /// <param name="thickness">Фактическая толщина панели (DIP).</param>
    /// <param name="dockVisible">Панель сейчас на экране.</param>
    public static bool IsInRevealBand(
        DockPosition position,
        double x,
        double y,
        double viewportWidth,
        double viewportHeight,
        double thickness,
        bool dockVisible)
    {
        if (viewportWidth <= 0 || viewportHeight <= 0)
        {
            return false;
        }

        var band = dockVisible
            ? Math.Max(thickness, HiddenRevealBand)
            : HiddenRevealBand;

        return position switch
        {
            // Небольшой запас вниз/вверх: курсор у самого края (или за ним
            // при захвате) всё ещё считается наведённым на кромку.
            DockPosition.Bottom => y >= viewportHeight - band,
            DockPosition.Top => y <= band,
            DockPosition.Left => x <= band,
            DockPosition.Right => x >= viewportWidth - band,
            _ => false,
        };
    }
}
