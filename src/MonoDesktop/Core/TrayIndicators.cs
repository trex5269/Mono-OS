using System;
using System.Globalization;

namespace MonoDesktop.Core;

/// <summary>
/// Чистая логика системного трея: глифы громкости, текст сети и язык раскладки.
/// Без Win32/WinRT — полностью покрыта юнит-тестами.
/// </summary>
public static class TrayIndicators
{
    /// <summary>Громкость в границах 0..100.</summary>
    public static int NormalizePercent(int percent)
        => Math.Clamp(percent, 0, 100);

    /// <summary>Глиф Segoe MDL2 для громкости: mute / тихо / громко.</summary>
    public static string VolumeGlyph(bool isMuted, int percent)
    {
        if (isMuted || percent <= 0)
        {
            return "\uE74F"; // Mute
        }

        return percent <= 50 ? "\uE768" : "\uE769"; // Volume1 / Volume2
    }

    /// <summary>Глиф сети: Wi-Fi (E701) или Ethernet (E839).</summary>
    public static string NetworkGlyph(bool isWlan)
        => isWlan ? "\uE701" : "\uE839";

    /// <summary>Текст состояния сети для флайаута/подсказки.</summary>
    public static string FormatNetwork(bool connected, bool hasInternet, string profileName)
    {
        if (!connected)
        {
            return "Нет подключения к сети";
        }

        var name = string.IsNullOrWhiteSpace(profileName)
            ? "Сеть"
            : profileName.Trim();

        return hasInternet
            ? $"{name} · доступ в интернет"
            : $"{name} · без доступа в интернет";
    }

    /// <summary>
    /// Короткое имя языка по KLID раскладки (младшее слово HKL):
    /// «ENG», «РУС» … при неизвестном — hex-код, при пустом — пустая строка.
    /// </summary>
    public static string FormatLanguageTag(uint nativeHkl)
    {
        if (nativeHkl == 0)
        {
            return string.Empty;
        }

        var lang = nativeHkl & 0xFFFF;
        return lang switch
        {
            0x0409 or 0x0809 or 0x0C09 or 0x1009 or 0x1409 or 0x1809 => "ENG",
            0x0419 or 0x0819 => "РУС",
            0x0422 => "УКР",
            0x0423 => "БЕЛ",
            0x0407 or 0x0807 or 0x0C07 => "DEU",
            0x040C or 0x080C or 0x100C => "FRA",
            0x040A or 0x080A or 0x0C0A => "ESP",
            0x0410 => "ITA",
            0x0415 => "POL",
            0x0416 or 0x0418 => "POR",
            0x0411 => "JPN",
            0x0412 => "KOR",
            0x0404 or 0x0804 => "CHN",
            0x041F => "TUR",
            _ => lang.ToString("X4", CultureInfo.InvariantCulture),
        };
    }
}
