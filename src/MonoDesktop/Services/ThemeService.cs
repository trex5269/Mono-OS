using System;
using System.Diagnostics;
using Microsoft.UI.Xaml;
using MonoDesktop.Models;
using Windows.UI.ViewManagement;

namespace MonoDesktop.Services;

/// <summary>
/// Управляет темой оформления: выбор, применение к корневому элементу,
/// сохранение и восстановление выбора в реестре (HKCU\Software\MonoOS).
/// </summary>
/// <remarks>
/// В WinUI 3 <see cref="Application.RequestedTheme"/> можно задать только до
/// активации окна, поэтому рантайм-переключение выполняется через
/// <see cref="FrameworkElement.RequestedTheme"/> корневого элемента.
/// </remarks>
public sealed class ThemeService
{
    private const string DefaultRegistryPath = "Software\\MonoOS";
    private const string RegistryValueName = "LastTheme";

    private readonly string _registryPath;
    private FrameworkElement? _themeRoot;

    /// <param name="registryPath">
    /// Путь в HKCU для хранения темы. Параметр нужен тестам (свой путь —
    /// чтобы не трогать настройки пользователя); в приложении используется default.
    /// </param>
    public ThemeService(string? registryPath = null)
    {
        _registryPath = registryPath ?? DefaultRegistryPath;
    }

    /// <summary>Выбранная тема. Default означает «как в системе».</summary>
    public Theme CurrentTheme { get; private set; } = Theme.Default;

    /// <summary>Вызывается после фактической смены темы.</summary>
    public event EventHandler<Theme>? ThemeChanged;

    /// <summary>
    /// Загружает сохранённую тему; при отсутствии — учитывает режим высокой
    /// контрастности системы. Привязывает применение темы к корневому элементу.
    /// </summary>
    public void Initialize(FrameworkElement? themeRoot = null)
    {
        CurrentTheme = GetSavedTheme()
            ?? (IsSystemHighContrast() ? Theme.Dark : Theme.Default);

        AttachRoot(themeRoot);
    }

    /// <summary>Задаёт корневой элемент, к которому применяется тема.</summary>
    public void AttachRoot(FrameworkElement? themeRoot)
    {
        _themeRoot = themeRoot;
        ApplyCurrentTheme();
    }

    public void SetTheme(Theme theme)
    {
        if (CurrentTheme == theme)
        {
            return;
        }

        CurrentTheme = theme;
        ApplyCurrentTheme();
        SaveTheme();

        ThemeChanged?.Invoke(this, theme);
    }

    /// <summary>Переключает Light/Dark. Если текущая тема Default — выбирает Dark.</summary>
    public void ToggleTheme()
        => SetTheme(CurrentTheme == Theme.Dark ? Theme.Light : Theme.Dark);

    /// <summary>Тёмная ли тема фактически — с учётом системной, если выбран Default.</summary>
    public bool IsDarkThemeEffective()
        => CurrentTheme switch
        {
            Theme.Dark => true,
            Theme.Light => false,
            _ => Application.Current.RequestedTheme == ApplicationTheme.Dark,
        };

    private void ApplyCurrentTheme()
    {
        if (_themeRoot is null)
        {
            return;
        }

        _themeRoot.RequestedTheme = CurrentTheme switch
        {
            Theme.Light => ElementTheme.Light,
            Theme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
    }

    private static bool IsSystemHighContrast()
    {
        try
        {
            return new AccessibilitySettings().HighContrast;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeService] High contrast check failed: {ex.Message}");
            return false;
        }
    }

    /// <returns>Сохранённая тема или null, если её нет/не удалось прочитать.</returns>
    private Theme? GetSavedTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(_registryPath);
            var value = key?.GetValue(RegistryValueName)?.ToString();
            return Enum.TryParse<Theme>(value, ignoreCase: true, out var theme) ? theme : null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeService] Failed to read saved theme: {ex.Message}");
            return null;
        }
    }

    private void SaveTheme()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(_registryPath);
            key.SetValue(RegistryValueName, CurrentTheme.ToString());
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeService] Failed to save theme: {ex.Message}");
        }
    }
}
