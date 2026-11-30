using System;
using System.IO;

namespace MonoDesktop.Core;

/// <summary>
/// Разбор пути запуска для чипа Dock (Stage 12.1).
///
/// Первопричина «закрепление MSIX-приложения показывает «Microsoft»»:
/// имя выводилось через <c>Path.GetFileNameWithoutExtension</c>, а путь
/// <c>shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App</c>
/// содержит обратные слэши внутри AUMID — в качестве имени получался
/// первый сегмент пакета. Иконка тоже не находилась, потому что
/// shell:-путь не является файлом.
///
/// Логика вынесена в Core — полностью тестируемая, без Win32.
/// </summary>
public static class LaunchPathInfo
{
    private const string MsixPrefix = "shell:AppsFolder";

    /// <summary>Путь относится к MSIX-приложению (shell:AppsFolder\…!AppId).</summary>
    public static bool IsMsix(string launchPath)
        => !string.IsNullOrWhiteSpace(launchPath)
           && launchPath.StartsWith(MsixPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Встроенное приложение Mono (не MSIX, не файл).</summary>
    public static bool IsMonoApp(string launchPath) => MonoAppCatalog.IsMonoApp(launchPath);

    /// <summary>
    /// Имя для чипа. Явное имя из каталога имеет приоритет; иначе — по пути.
    /// Для MSIX берётся AppId после «!», для файлов — имя без расширения.
    /// </summary>
    public static string DisplayName(string launchPath, string? catalogName = null)
    {
        if (!string.IsNullOrWhiteSpace(catalogName))
        {
            return catalogName.Trim();
        }

        if (MonoAppCatalog.Find(launchPath) is { } monoApp)
        {
            return monoApp.Name;
        }

        if (string.IsNullOrWhiteSpace(launchPath))
        {
            return string.Empty;
        }

        if (IsMsix(launchPath))
        {
            var bang = launchPath.LastIndexOf('!');
            return bang >= 0 && bang + 1 < launchPath.Length
                ? launchPath[(bang + 1)..]
                : launchPath;
        }

        var fileName = Path.GetFileNameWithoutExtension(launchPath);
        return string.IsNullOrWhiteSpace(fileName) ? launchPath : fileName;
    }

    /// <summary>
    /// Можно ли извлечь иконку из самого пути запуска (file-system путь).
    /// MSIX и встроенные приложения Mono — нет.
    /// </summary>
    public static bool CanExtractIconFromPath(string launchPath)
        => !IsMsix(launchPath) && !IsMonoApp(launchPath) && !string.IsNullOrWhiteSpace(launchPath);
}
