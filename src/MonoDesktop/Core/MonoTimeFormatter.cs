using System;
using System.Globalization;

namespace MonoDesktop.Core;

/// <summary>
/// Чистое форматирование времени и дат Mono OS — без зависимостей от WinUI,
/// покрывается unit-тестами. Культура передаётся явно; null = CurrentCulture.
/// </summary>
public static class MonoTimeFormatter
{
    /// <summary>Короткое время для часов: «HH:mm».</summary>
    public static string ToShortTime(DateTime value, CultureInfo? culture = null)
        => value.ToString("HH:mm", culture);

    /// <summary>Числовой формат даты для дока: «dd.MM.yyyy».</summary>
    public static string ToNumericDate(DateTime value, CultureInfo? culture = null)
        => value.ToString("dd.MM.yyyy", culture);

    /// <summary>Длинная дата для виджета на рабочем столе: «dddd, d MMMM» (ru: «пятница, 27 ноября»).</summary>
    public static string ToLongDate(DateTime value, CultureInfo? culture = null)
        => value.ToString("dddd, d MMMM", culture);
}
