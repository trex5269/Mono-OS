using System.Globalization;
using MonoDesktop.Core;

namespace MonoDesktop.Tests;

public class MonoTimeFormatterTests
{
    private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

    [Fact]
    public void ToShortTime_formats_hours_and_minutes_zero_padded()
    {
        var value = new DateTime(2026, 11, 27, 9, 5, 0);
        Assert.Equal("09:05", MonoTimeFormatter.ToShortTime(value, Ru));
    }

    [Fact]
    public void ToShortTime_formats_evening()
    {
        var value = new DateTime(2026, 11, 27, 21, 47, 0);
        Assert.Equal("21:47", MonoTimeFormatter.ToShortTime(value, Ru));
    }

    [Fact]
    public void ToNumericDate_formats_zero_padded_numeric_date()
    {
        var value = new DateTime(2026, 11, 27, 12, 0, 0);
        Assert.Equal("27.11.2026", MonoTimeFormatter.ToNumericDate(value, Ru));
    }

    [Fact]
    public void ToLongDate_formats_weekday_and_month_in_ru()
    {
        // 27 ноября 2026 — пятница.
        var value = new DateTime(2026, 11, 27, 12, 0, 0);
        Assert.Equal("пятница, 27 ноября", MonoTimeFormatter.ToLongDate(value, Ru));
    }

    [Fact]
    public void Formatters_do_not_throw_with_current_culture()
    {
        var value = DateTime.Now;
        Assert.False(string.IsNullOrWhiteSpace(MonoTimeFormatter.ToShortTime(value)));
        Assert.False(string.IsNullOrWhiteSpace(MonoTimeFormatter.ToNumericDate(value)));
        Assert.False(string.IsNullOrWhiteSpace(MonoTimeFormatter.ToLongDate(value)));
    }
}
