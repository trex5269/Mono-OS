using System.Runtime.InteropServices;
using MonoDesktop.Core;

namespace MonoDesktop.Tests;

public class MonoSystemInfoTests
{
    [Fact]
    public void FormatWindowsVersion_with_display_version()
    {
        var result = MonoSystemInfo.FormatWindowsVersion("22H2", "19045", 4046);
        Assert.Equal("Windows 22H2 (сборка 19045.4046)", result);
    }

    [Fact]
    public void FormatWindowsVersion_contains_display_and_build()
    {
        var result = MonoSystemInfo.FormatWindowsVersion("22H2", "19045", 4046);
        Assert.Contains("22H2", result);
        Assert.Contains("19045.4046", result);
        Assert.StartsWith("Windows", result);
    }

    [Fact]
    public void FormatWindowsVersion_without_display_version_omits_it()
    {
        var result = MonoSystemInfo.FormatWindowsVersion(null, "19045", 100);
        Assert.Equal("Windows (сборка 19045.100)", result);
    }

    [Fact]
    public void FormatWindowsVersion_with_empty_display_version_omits_it()
    {
        var result = MonoSystemInfo.FormatWindowsVersion("", "26100", 1);
        Assert.Equal("Windows (сборка 26100.1)", result);
    }

    [Fact]
    public void FormatWindowsVersion_missing_build_reports_unknown()
    {
        var result = MonoSystemInfo.FormatWindowsVersion("22H2", null, 0);
        Assert.Equal("Windows (неизвестная сборка)", result);
    }

    [Fact]
    public void FormatArchitecture_maps_common_values()
    {
        Assert.Equal("x64", MonoSystemInfo.FormatArchitecture(Architecture.X64));
        Assert.Equal("x86", MonoSystemInfo.FormatArchitecture(Architecture.X86));
        Assert.Equal("ARM64", MonoSystemInfo.FormatArchitecture(Architecture.Arm64));
        Assert.Equal("Wasm", MonoSystemInfo.FormatArchitecture(Architecture.Wasm));
    }
}
