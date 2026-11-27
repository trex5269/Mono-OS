using System;
using System.Reflection;
using System.Runtime.InteropServices;
using MonoDesktop.Core;

namespace MonoDesktop.Services;

/// <summary>Системная информация и метаданные приложения для окна «О программе».</summary>
public sealed class SystemInfoService
{
    public string AppVersion { get; }
    public string Copyright { get; }
    public string WindowsVersion { get; }
    public string Architecture { get; }

    public SystemInfoService()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(SystemInfoService).Assembly;

        AppVersion = "v" + (assembly.GetName().Version?.ToString(3) ?? "0.0.0");
        Copyright = assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright
                    ?? "© Mono OS Project";
        Architecture = MonoSystemInfo.FormatArchitecture(RuntimeInformation.OSArchitecture);
        WindowsVersion = ReadWindowsVersion();
    }

    private static string ReadWindowsVersion()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion");

            var displayVersion = key?.GetValue("DisplayVersion")?.ToString();
            var build = key?.GetValue("CurrentBuildNumber")?.ToString();
            var ubr = (int?)key?.GetValue("UBR") ?? 0;

            return MonoSystemInfo.FormatWindowsVersion(displayVersion, build, ubr);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[SystemInfo] Windows version read failed: {ex.Message}");
            return "Windows";
        }
    }
}
