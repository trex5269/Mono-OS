using System;
using System.Reflection;

namespace MonoDesktop.Core;

/// <summary>
/// ЕДИНЫЙ источник версии Mono OS (Stage 12.4).
///
/// Первопричина рассинхронизации: карточка рабочего стола показывала
/// hardcoded «v0.2.0», тогда как csproj объявлял 0.1.0 — версия в UI жила
/// отдельно от сборки. Теперь версия ЧИТАЕТСЯ из метаданных сборки, а
/// единственное место, где она задаётся, — <c>MonoDesktop.csproj</c>
/// (<c>&lt;Version&gt;</c> → AssemblyVersion/FileVersion/ProductVersion).
///
/// Никаких «красивых» строк: отображается ровно то, что в сборке.
/// </summary>
public static class MonoAppInfo
{
    /// <summary>Версия сборки без префикса: «0.1.0».</summary>
    public static string Version { get; } = ReadVersion();

    /// <summary>Версия с префиксом «v» для подписей UI: «v0.1.0».</summary>
    public static string DisplayVersion => "v" + Version;

    /// <summary>Строка карточки рабочего стола: «Desktop Shell v0.1.0».</summary>
    public static string ShellCaption => "Desktop Shell " + DisplayVersion;

    /// <summary>
    /// Версия из атрибута сборки (три компонента). Отсутствие/ошибка —
    /// «0.0.0», чтобы UI никогда не показывал null.
    /// </summary>
    private static string ReadVersion()
    {
        try
        {
            var assembly = typeof(MonoAppInfo).Assembly;
            var fromAttribute = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion;

            // Информационная версия может содержать суффикс «+<sha>» (SDK) —
            // берём только числовую часть, чтобы подпись оставалась стабильной.
            if (!string.IsNullOrWhiteSpace(fromAttribute))
            {
                var plus = fromAttribute.IndexOf('+');
                var trimmed = plus > 0 ? fromAttribute[..plus] : fromAttribute;
                if (System.Version.TryParse(trimmed, out var parsed))
                {
                    return parsed.ToString(3);
                }

                return trimmed;
            }

            return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }
        catch (Exception)
        {
            return "0.0.0";
        }
    }
}
