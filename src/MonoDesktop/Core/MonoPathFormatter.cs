using System;
using System.Collections.Generic;
using System.Globalization;

namespace MonoDesktop.Core;

/// <summary>
/// Чистое форматирование файловых величин (размеры, даты, типы) — без WinUI,
/// покрывается unit-тестами. Культура передаётся явно; null = CurrentCulture.
/// </summary>
public static class MonoPathFormatter
{
    private static readonly string[] SizeUnits = { "Б", "КБ", "МБ", "ГБ", "ТБ" };

    private static readonly Dictionary<string, string> TypeByExtension =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".txt"] = "Текстовый документ",
            [".md"] = "Документ Markdown",
            [".doc"] = "Документ Word",
            [".docx"] = "Документ Word",
            [".xls"] = "Книга Excel",
            [".xlsx"] = "Книга Excel",
            [".ppt"] = "Презентация PowerPoint",
            [".pptx"] = "Презентация PowerPoint",
            [".pdf"] = "PDF-документ",
            [".png"] = "Изображение PNG",
            [".jpg"] = "Изображение JPEG",
            [".jpeg"] = "Изображение JPEG",
            [".gif"] = "Изображение GIF",
            [".bmp"] = "Изображение BMP",
            [".webp"] = "Изображение WebP",
            [".svg"] = "Изображение SVG",
            [".mp3"] = "Аудиофайл",
            [".wav"] = "Аудиофайл",
            [".flac"] = "Аудиофайл",
            [".mp4"] = "Видеофайл",
            [".mkv"] = "Видеофайл",
            [".avi"] = "Видеофайл",
            [".mov"] = "Видеофайл",
            [".zip"] = "Архив ZIP",
            [".7z"] = "Архив 7Z",
            [".rar"] = "Архив RAR",
            [".tar"] = "Архив TAR",
            [".gz"] = "Архив GZ",
            [".tgz"] = "Архив TAR.GZ",
            [".exe"] = "Приложение",
            [".msi"] = "Установщик",
            [".dll"] = "Библиотека",
            [".cs"] = "Исходный код C#",
            [".xaml"] = "Разметка XAML",
            [".json"] = "Данные JSON",
            [".xml"] = "Данные XML",
            [".sln"] = "Решение Visual Studio",
            [".csproj"] = "Проект C#",
            [".lnk"] = "Ярлык",
        };

    /// <summary>Человекочитаемый размер: «512 Б», «245 КБ», «1,5 МБ».</summary>
    public static string FormatSize(long bytes, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;

        if (bytes < 0)
        {
            return "—";
        }

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < SizeUnits.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // Целые значения — без десятых (2 ГБ), дробные — с десятыми (1,5 МБ).
        var format = value == Math.Floor(value) ? "0" : "0.0";
        return value.ToString(format, culture) + " " + SizeUnits[unit];
    }

    /// <summary>Дата изменения в списках: «27.11.2026 21:44».</summary>
    public static string FormatFileDateTime(DateTime value, CultureInfo? culture = null)
        => value.ToString("dd.MM.yyyy HH:mm", culture);

    /// <summary>«Папка», «Изображение PNG», «Файл .xyz».</summary>
    public static string FormatFileType(string name, bool isFolder)
    {
        if (isFolder)
        {
            return "Папка";
        }

        var extension = System.IO.Path.GetExtension(name);
        return string.IsNullOrEmpty(extension)
            ? "Файл"
            : TypeByExtension.TryGetValue(extension, out var description)
                ? description
                : "Файл " + extension;
    }
}
