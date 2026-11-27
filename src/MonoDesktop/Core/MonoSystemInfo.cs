using System;
using System.Runtime.InteropServices;

namespace MonoDesktop.Core;

/// <summary>Чистое форматирование системной информации — покрывается unit-тестами.</summary>
public static class MonoSystemInfo
{
    /// <summary>«Windows 10 22H2 (сборка 19045.4046)» / «Windows (сборка …)» / «Windows (неизвестная сборка)».</summary>
    public static string FormatWindowsVersion(string? displayVersion, string? build, int ubr)
    {
        if (string.IsNullOrWhiteSpace(build))
        {
            return "Windows (неизвестная сборка)";
        }

        return string.IsNullOrWhiteSpace(displayVersion)
            ? $"Windows (сборка {build}.{ubr})"
            : $"Windows {displayVersion} (сборка {build}.{ubr})";
    }

    /// <summary>«x64» / «x86» / «ARM64».</summary>
    public static string FormatArchitecture(Architecture architecture)
        => architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.X86 => "x86",
            Architecture.Arm64 => "ARM64",
            _ => architecture.ToString(),
        };
}
