using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>Данные окна «О программе».</summary>
public sealed class AboutViewModel
{
    public AboutViewModel(SystemInfoService systemInfo)
    {
        AppVersion = systemInfo.AppVersion;
        WindowsVersion = systemInfo.WindowsVersion;
        Architecture = systemInfo.Architecture;
        Copyright = systemInfo.Copyright;
    }

    /// <summary>Версия Mono OS, например «v0.1.0».</summary>
    public string AppVersion { get; }

    /// <summary>Например «Windows 10 22H2 (сборка 19045.4046)».</summary>
    public string WindowsVersion { get; }

    /// <summary>Например «x64».</summary>
    public string Architecture { get; }

    /// <summary>Например «© 2026 Mono OS Project».</summary>
    public string Copyright { get; }
}
