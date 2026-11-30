using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// Имя/иконка закрепления для чипа Dock (Stage 12.1). Регрессия: MSIX-путь
/// давал имя «Microsoft», а иконка не извлекалась вовсе.
/// </summary>
public sealed class LaunchPathInfoTests
{
    private const string MsixPath =
        @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";

    /// <summary>Ядро дефекта: имя бралось как первый сегмент пути.</summary>
    [Fact]
    public void Msix_path_does_not_yield_package_prefix_as_name()
    {
        Assert.NotEqual("Microsoft", LaunchPathInfo.DisplayName(MsixPath));
    }

    [Fact]
    public void Msix_path_name_is_app_id_after_bang()
    {
        Assert.Equal("App", LaunchPathInfo.DisplayName(MsixPath));
    }

    [Fact]
    public void Msix_path_is_detected()
    {
        Assert.True(LaunchPathInfo.IsMsix(MsixPath));
        Assert.True(LaunchPathInfo.IsMsix(@"SHELL:APPSFOLDER\x!Y"));
        Assert.False(LaunchPathInfo.IsMsix(@"C:\Tools\App.exe"));
    }

    /// <summary>Имя из каталога приложений имеет приоритет над выводом из пути.</summary>
    [Fact]
    public void Catalog_name_has_priority()
    {
        Assert.Equal("Калькулятор", LaunchPathInfo.DisplayName(MsixPath, "Калькулятор"));
        Assert.Equal("Калькулятор", LaunchPathInfo.DisplayName(@"C:\x\calc.exe", " Калькулятор "));
    }

    [Fact]
    public void Exe_path_name_is_file_name_without_extension()
    {
        Assert.Equal("App", LaunchPathInfo.DisplayName(@"C:\Tools\App.exe"));
        Assert.Equal("Tool", LaunchPathInfo.DisplayName(@"C:\Tools\Tool.lnk"));
    }

    /// <summary>Встроенное приложение Mono называется по каталогу Mono.</summary>
    [Fact]
    public void Mono_app_uses_catalog_name()
    {
        Assert.Equal("Mono Web", LaunchPathInfo.DisplayName(MonoAppCatalog.BrowserId));
    }

    /// <summary>Из shell:-пути иконку извлечь нельзя — каталог даёт PNG.</summary>
    [Fact]
    public void Msix_path_cannot_provide_icon()
    {
        Assert.False(LaunchPathInfo.CanExtractIconFromPath(MsixPath));
        Assert.True(LaunchPathInfo.CanExtractIconFromPath(@"C:\Tools\App.exe"));
    }

    /// <summary>Mono-приложения рисуют глиф, а не извлекают иконку из пути.</summary>
    [Fact]
    public void Mono_app_has_no_file_icon()
    {
        Assert.False(LaunchPathInfo.CanExtractIconFromPath(MonoAppCatalog.NotesId));
    }
}
