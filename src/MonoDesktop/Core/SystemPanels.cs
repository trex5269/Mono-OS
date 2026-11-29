using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>Ячейка календаря (день месяца).</summary>
public sealed class CalendarDay
{
    public CalendarDay(DateTime date, bool isCurrentMonth, bool isToday)
    {
        Date = date;
        IsCurrentMonth = isCurrentMonth;
        IsToday = isToday;
    }

    public DateTime Date { get; }

    /// <summary>День принадлежит отображаемому месяцу (иначе — «хвост» сетки).</summary>
    public bool IsCurrentMonth { get; }

    public bool IsToday { get; }

    /// <summary>Число месяца для UI.</summary>
    public string DayText => Date.Day.ToString(CultureInfo.InvariantCulture);

    /// <summary>Можно ли нажать (только дни текущего месяца).</summary>
    public bool IsSelectable => IsCurrentMonth;
}

/// <summary>
/// Календарь для панели часов (Stage 9.5): сетка 6×7 с понедельника,
/// заголовок месяца и навигация. Чистая логика — тестируемая.
/// </summary>
public static class CalendarLogic
{
    /// <summary>Названия дней недели (пн..вс) — фиксированный порядок, как в Windows.</summary>
    public static IReadOnlyList<string> WeekdayHeaders { get; } =
        new[] { "Пн", "Вт", "Ср", "Чт", "Пт", "Сб", "Вс" };

    /// <summary>Заголовок месяца: «ноябрь 2026» (родительный падеж не нужен).</summary>
    public static string MonthTitle(DateTime date, CultureInfo? culture = null)
        => date.ToString("MMMM yyyy", culture ?? CultureInfo.CurrentCulture);

    /// <summary>
    /// Сетка месяца: всегда 42 ячейки (6 недель) — высота панели не «прыгает».
    /// Неделя начинается с понедельника.
    /// </summary>
    public static List<CalendarDay> BuildMonth(DateTime anyDayInMonth, DateTime today)
    {
        var firstOfMonth = new DateTime(anyDayInMonth.Year, anyDayInMonth.Month, 1);

        // День недели первого числа: Monday = 0 … Sunday = 6.
        var offset = ((int)firstOfMonth.DayOfWeek + 6) % 7;
        var gridStart = firstOfMonth.AddDays(-offset);

        var result = new List<CalendarDay>(42);
        for (var i = 0; i < 42; i++)
        {
            var date = gridStart.AddDays(i);
            result.Add(new CalendarDay(
                date,
                isCurrentMonth: date.Month == firstOfMonth.Month && date.Year == firstOfMonth.Year,
                isToday: date.Date == today.Date));
        }

        return result;
    }

    /// <summary>Следующий месяц от любой даты (с сохранением дня 1).</summary>
    public static DateTime NextMonth(DateTime date)
        => new DateTime(date.Year, date.Month, 1).AddMonths(1);

    /// <summary>Предыдущий месяц.</summary>
    public static DateTime PreviousMonth(DateTime date)
        => new DateTime(date.Year, date.Month, 1).AddMonths(-1);

    /// <summary>Короткая дата для панели: «29.11.2026, воскресенье».</summary>
    public static string FullDateText(DateTime date, CultureInfo? culture = null)
        => date.ToString("dd.MM.yyyy, dddd", culture ?? CultureInfo.CurrentCulture);
}

/// <summary>
/// Пункт панели быстрых настроек: действие либо честная пометка
/// «не поддерживается» (заглушек с имитацией работы нет).
/// </summary>
public sealed class QuickSettingItem
{
    public QuickSettingItem(
        string id, string title, string glyph, string valueText, bool isAvailable, string? unavailableReason = null)
    {
        Id = id;
        Title = title;
        Glyph = glyph;
        ValueText = valueText;
        IsAvailable = isAvailable;
        UnavailableReason = unavailableReason;
    }

    public string Id { get; }
    public string Title { get; }

    /// <summary>Глиф Segoe MDL2 Assets.</summary>
    public string Glyph { get; }

    /// <summary>Текущее значение/состояние текстом.</summary>
    public string ValueText { get; }

    /// <summary>false — действие недоступно, кнопка неактивна с пояснением.</summary>
    public bool IsAvailable { get; }

    /// <summary>Почему недоступно (показывается пользователю).</summary>
    public string UnavailableReason { get; }

    public string AutomationName
        => IsAvailable ? $"{Title}: {ValueText}" : $"{Title}: не поддерживается";
}

/// <summary>
/// Чистая сборка пунктов быстрых настроек (Stage 9.5). Без UI: значения
/// приходят из сервисов, поэтому состояние всегда реальное.
/// </summary>
public static class QuickSettingsBuilder
{
    public const string VolumeId = "volume";
    public const string NetworkId = "network";
    public const string LanguageId = "language";
    public const string ThemeId = "theme";
    public const string BluetoothId = "bluetooth";
    public const string NightLightId = "nightlight";
    public const string ProjectId = "project";

    /// <param name="volumePercent">Громкость 0..100 (реальная, из WASAPI).</param>
    /// <param name="isMuted">Звук выключен.</param>
    /// <param name="networkText">Состояние сети текстом.</param>
    /// <param name="languageText">Раскладка («РУС»/«ENG»).</param>
    /// <param name="isDark">Тёмная тема активна.</param>
    public static List<QuickSettingItem> Build(
        int volumePercent,
        bool isMuted,
        string? networkText,
        string? languageText,
        bool isDark)
    {
        return new List<QuickSettingItem>
        {
            new(VolumeId, "Звук", "\uE767",
                isMuted ? "Выключен" : $"{Math.Clamp(volumePercent, 0, 100)}%",
                isAvailable: true),

            new(NetworkId, "Сеть", "\uE701",
                string.IsNullOrWhiteSpace(networkText) ? "Нет подключения" : networkText,
                isAvailable: true),

            new(LanguageId, "Раскладка", "\uE8D2",
                string.IsNullOrWhiteSpace(languageText) ? "—" : languageText,
                isAvailable: true),

            new(ThemeId, "Тема", "\uE793",
                isDark ? "Тёмная" : "Светлая",
                isAvailable: true),

            // Честно: управление Bluetooth требует отдельного стека и разрешений.
            new(BluetoothId, "Bluetooth", "\uE702",
                "Управление в Windows", isAvailable: false,
                "Управление Bluetooth доступно в параметрах Windows."),

            // Честно: ночной свет — функция драйвера/Display, не оболочки.
            new(NightLightId, "Ночной свет", "\uE706",
                "Управление в Windows", isAvailable: false,
                "Ночной свет настраивается в параметрах Windows."),

            // Честно: проекция требует UI проекции Windows.
            new(ProjectId, "Проецировать", "\uE7F4",
                "Win+P в Windows", isAvailable: false,
                "Проекция экрана вызывается сочетанием Win+P в Windows."),
        };
    }

    /// <summary>
    /// Календарная сетка текущего месяца (для панели часов).
    /// </summary>
    public static ObservableCollection<CalendarDay> BuildCalendar(DateTime now)
        => new(CalendarLogic.BuildMonth(now, now));
}
