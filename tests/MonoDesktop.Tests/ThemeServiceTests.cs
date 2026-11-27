using Microsoft.Win32;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.Tests;

/// <summary>
/// Тесты ThemeService на изолированном пути реестра HKCU\Software\MonoOS.Tests —
/// настройки пользователя в Software\MonoOS не затрагиваются.
/// </summary>
public class ThemeServiceTests : IDisposable
{
    private const string TestPath = "Software\\MonoOS.Tests";

    [Fact]
    public void Save_and_load_roundtrip()
    {
        new ThemeService(TestPath).SetTheme(Theme.Dark);

        var reloaded = new ThemeService(TestPath);
        reloaded.Initialize(themeRoot: null);

        Assert.Equal(Theme.Dark, reloaded.CurrentTheme);
    }

    [Fact]
    public void Invalid_registry_value_falls_back_to_default()
    {
        WriteValue("NotATheme");

        var service = new ThemeService(TestPath);
        service.Initialize(themeRoot: null);

        Assert.Equal(Theme.Default, service.CurrentTheme);
    }

    [Fact]
    public void Parsing_is_case_insensitive()
    {
        WriteValue("dark");

        var service = new ThemeService(TestPath);
        service.Initialize(themeRoot: null);

        Assert.Equal(Theme.Dark, service.CurrentTheme);
    }

    [Fact]
    public void Missing_registry_value_means_default()
    {
        DeleteKey();

        var service = new ThemeService(TestPath);
        service.Initialize(themeRoot: null);

        Assert.Equal(Theme.Default, service.CurrentTheme);
    }

    [Fact]
    public void SetTheme_persists_and_raises_effective_theme_event()
    {
        var service = new ThemeService(TestPath);
        bool? raisedIsDark = null;
        service.EffectiveThemeChanged += (_, isDark) => raisedIsDark = isDark;

        service.SetTheme(Theme.Light);

        Assert.False(raisedIsDark); // Light — не тёмная
        Assert.Equal("Light", ReadValue());
    }

    [Fact]
    public void SetTheme_same_value_is_noop()
    {
        var service = new ThemeService(TestPath);
        service.SetTheme(Theme.Light);
        service.SetTheme(Theme.Light);

        Assert.Equal(Theme.Light, service.CurrentTheme);
    }

    [Fact]
    public void Default_theme_persists_roundtrip()
    {
        var first = new ThemeService(TestPath);
        first.SetTheme(Theme.Light);
        first.SetTheme(Theme.Default);

        Assert.Equal(Theme.Default, first.CurrentTheme);

        var reloaded = new ThemeService(TestPath);
        reloaded.Initialize(themeRoot: null);

        Assert.Equal(Theme.Default, reloaded.CurrentTheme);
    }

    public void Dispose()
    {
        DeleteKey();
        using var parent = Registry.CurrentUser.OpenSubKey("Software", writable: true);
        parent?.DeleteSubKeyTree("MonoOS.Tests", throwOnMissingSubKey: false);
    }

    private static void WriteValue(string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(TestPath);
        key.SetValue("LastTheme", value);
    }

    private static string? ReadValue()
    {
        using var key = Registry.CurrentUser.OpenSubKey(TestPath);
        return key?.GetValue("LastTheme")?.ToString();
    }

    private static void DeleteKey()
    {
        using var parent = Registry.CurrentUser.OpenSubKey("Software", writable: true);
        parent?.DeleteSubKeyTree("MonoOS.Tests", throwOnMissingSubKey: false);
    }
}
