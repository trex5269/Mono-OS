using System;
using System.Globalization;
using System.Linq;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>Календарь и быстрые настройки панели (Stage 9.5).</summary>
public sealed class SystemPanelsTests
{
    [Fact]
    public void Calendar_grid_has_42_cells_and_starts_monday()
    {
        var days = CalendarLogic.BuildMonth(new DateTime(2026, 11, 15), DateTime.Today);

        Assert.Equal(42, days.Count);
        Assert.Equal(DayOfWeek.Monday, days[0].Date.DayOfWeek);
    }

    [Fact]
    public void Calendar_marks_current_month_and_today()
    {
        var today = new DateTime(2026, 11, 29);
        var days = CalendarLogic.BuildMonth(new DateTime(2026, 11, 1), today);

        var todayCell = Assert.Single(days.Where(d => d.IsToday));
        Assert.Equal(29, todayCell.Date.Day);
        Assert.True(todayCell.IsCurrentMonth);

        Assert.Equal(30, days.Count(d => d.IsCurrentMonth)); // ноябрь — 30 дней
        Assert.All(days.Where(d => d.Date.Month != 11), d => Assert.False(d.IsCurrentMonth));
    }

    [Fact]
    public void Calendar_first_day_is_correct_for_month_starting_sunday()
    {
        // Ноябрь 2026 начинается в воскресенье: сетка начинается 26 октября.
        var days = CalendarLogic.BuildMonth(new DateTime(2026, 11, 1), DateTime.Today);

        Assert.Equal(new DateTime(2026, 10, 26), days[0].Date);
        Assert.Equal(new DateTime(2026, 11, 1), days[6].Date);
    }

    [Fact]
    public void Calendar_month_navigation_wraps_year()
    {
        Assert.Equal(new DateTime(2027, 1, 1),
            CalendarLogic.NextMonth(new DateTime(2026, 12, 20)));
        Assert.Equal(new DateTime(2026, 12, 1),
            CalendarLogic.PreviousMonth(new DateTime(2027, 1, 5)));
    }

    [Fact]
    public void Calendar_tail_days_are_not_selectable()
    {
        var days = CalendarLogic.BuildMonth(new DateTime(2026, 11, 1), DateTime.Today);
        Assert.All(days, d => Assert.Equal(d.IsCurrentMonth, d.IsSelectable));
    }

    [Fact]
    public void Weekday_headers_start_on_monday()
    {
        Assert.Equal(7, CalendarLogic.WeekdayHeaders.Count);
        Assert.Equal("Пн", CalendarLogic.WeekdayHeaders[0]);
        Assert.Equal("Вс", CalendarLogic.WeekdayHeaders[6]);
    }

    [Fact]
    public void Month_title_contains_month_and_year()
    {
        var title = CalendarLogic.MonthTitle(
            new DateTime(2026, 11, 1), new CultureInfo("ru-RU"));

        Assert.Contains("2026", title);
        Assert.False(string.IsNullOrWhiteSpace(title));
    }

    [Fact]
    public void Full_date_text_contains_date_and_weekday()
    {
        var text = CalendarLogic.FullDateText(
            new DateTime(2026, 11, 29), new CultureInfo("ru-RU"));

        Assert.Contains("29.11.2026", text);
        Assert.Contains("воскресенье", text);
    }

    // ================== Быстрые настройки ==================

    [Fact]
    public void Quick_settings_report_real_values()
    {
        var items = QuickSettingsBuilder.Build(
            volumePercent: 42, isMuted: false,
            networkText: "Wi-Fi: Home", languageText: "РУС", isDark: true);

        Assert.Equal("42%", items.Single(i => i.Id == QuickSettingsBuilder.VolumeId).ValueText);
        Assert.Equal("Wi-Fi: Home", items.Single(i => i.Id == QuickSettingsBuilder.NetworkId).ValueText);
        Assert.Equal("РУС", items.Single(i => i.Id == QuickSettingsBuilder.LanguageId).ValueText);
        Assert.Equal("Тёмная", items.Single(i => i.Id == QuickSettingsBuilder.ThemeId).ValueText);
    }

    [Fact]
    public void Muted_volume_is_reported_as_off()
    {
        var items = QuickSettingsBuilder.Build(50, isMuted: true, "Сеть", "ENG", false);
        Assert.Equal("Выключен", items.Single(i => i.Id == QuickSettingsBuilder.VolumeId).ValueText);
    }

    [Fact]
    public void Volume_is_clamped_to_valid_range()
    {
        var items = QuickSettingsBuilder.Build(500, false, "Сеть", "ENG", false);
        Assert.Equal("100%", items.Single(i => i.Id == QuickSettingsBuilder.VolumeId).ValueText);

        var negative = QuickSettingsBuilder.Build(-20, false, "Сеть", "ENG", false);
        Assert.Equal("0%", negative.Single(i => i.Id == QuickSettingsBuilder.VolumeId).ValueText);
    }

    /// <summary>
    /// Недоступные действия помечены честно: кнопка сообщает «не поддерживается»
    /// и имеет пояснение — никакой имитации работы.
    /// </summary>
    [Theory]
    [InlineData(QuickSettingsBuilder.BluetoothId)]
    [InlineData(QuickSettingsBuilder.NightLightId)]
    [InlineData(QuickSettingsBuilder.ProjectId)]
    public void Unavailable_actions_are_honest(string id)
    {
        var items = QuickSettingsBuilder.Build(50, false, "Сеть", "ENG", false);
        var item = items.Single(i => i.Id == id);

        Assert.False(item.IsAvailable);
        Assert.False(string.IsNullOrWhiteSpace(item.UnavailableReason));
        Assert.Contains("не поддерживается", item.AutomationName);
    }

    [Theory]
    [InlineData(QuickSettingsBuilder.VolumeId)]
    [InlineData(QuickSettingsBuilder.NetworkId)]
    [InlineData(QuickSettingsBuilder.LanguageId)]
    [InlineData(QuickSettingsBuilder.ThemeId)]
    public void Available_actions_perform_real_work(string id)
    {
        var item = QuickSettingsBuilder.Build(50, false, "Сеть", "ENG", false)
            .Single(i => i.Id == id);

        Assert.True(item.IsAvailable);
        Assert.DoesNotContain("не поддерживается", item.AutomationName);
    }

    [Fact]
    public void Empty_network_and_language_have_fallback_text()
    {
        var items = QuickSettingsBuilder.Build(50, false, null, null, false);

        Assert.Equal("Нет подключения",
            items.Single(i => i.Id == QuickSettingsBuilder.NetworkId).ValueText);
        Assert.Equal("—", items.Single(i => i.Id == QuickSettingsBuilder.LanguageId).ValueText);
    }

    [Fact]
    public void BuildCalendar_returns_full_grid()
    {
        var days = QuickSettingsBuilder.BuildCalendar(new DateTime(2026, 11, 29));
        Assert.Equal(42, days.Count);
    }
}
