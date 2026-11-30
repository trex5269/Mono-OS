using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>
/// Встроенное приложение Mono (Stage 9.2): открывается страницей внутри
/// оболочки, а не отдельным процессом. Id стабилен — он попадает в ярлыки
/// рабочего стола и закрепления дока, поэтому менять его нельзя.
/// </summary>
/// <param name="Id">Стабильный идентификатор (например, "mono.calculator").</param>
/// <param name="Name">Отображаемое имя в лаунчере/ярлыках.</param>
/// <param name="Glyph">Глиф Segoe MDL2 Assets для иконки без PNG.</param>
/// <param name="Description">Короткое описание для лаунчера.</param>
public sealed record MonoAppDefinition(string Id, string Name, string Glyph, string Description);

/// <summary>
/// Реестр встроенных приложений Mono. Core не знает о WinUI: здесь только
/// данные, сопоставление Id → страница живёт в оболочке (ShellWindow).
/// </summary>
public static class MonoAppCatalog
{
    /// <summary>Вид приложения в каталоге (AppEntry.Kind) для встроенных.</summary>
    public const string Kind = "Mono";

    public const string CalculatorId = "mono.calculator";

    public const string NotesId = "mono.notes";

    public const string BrowserId = "mono.browser";

    /// <summary>Все встроенные приложения в порядке показа в лаунчере.</summary>
    public static IReadOnlyList<MonoAppDefinition> All { get; } = new List<MonoAppDefinition>
    {
        new(CalculatorId, "Калькулятор", "\uE8EF",
            "Вычисления, история и копирование результата"),
        new(NotesId, "Заметки", "\uE70B",
            "Заметки с автосохранением, поиском и защитой от потери"),
        // Stage 13.4: пользовательское имя — Mono Web. Id остаётся mono.browser:
        // он лежит в ярлыках, закреплениях и сессиях, менять его нельзя.
        new(BrowserId, "Mono Web", "\uE774",
            "Вкладки, поиск, закладки и история"),
    };

    /// <summary>Поиск по Id; null — не встроенное приложение.</summary>
    public static MonoAppDefinition? Find(string? id)
        => string.IsNullOrWhiteSpace(id)
            ? null
            : All.FirstOrDefault(app => string.Equals(app.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Является ли цель запуска встроенным приложением.</summary>
    public static bool IsMonoApp(string? launchPath) => Find(launchPath) is not null;
}
