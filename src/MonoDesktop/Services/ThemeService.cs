using System;
using System.Diagnostics;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using MonoDesktop.Models;
using Windows.UI.ViewManagement;

namespace MonoDesktop.Services;

/// <summary>
/// Управляет темой оформления Mono OS.
///
/// Режимы (<see cref="Theme"/>):
///   Default — следовать системной теме Windows (в т.ч. ЖИВО, при её смене);
///   Light / Dark — ручные режимы.
///
/// Выбор сохраняется в HKCU (в т.ч. Default) и восстанавливается при старте.
/// Применение — через RequestedTheme корневого элемента (в WinUI 3
/// Application.RequestedTheme после запуска менять нельзя).
///
/// Событие <see cref="EffectiveThemeChanged"/> сообщает «тёмная ли тема фактически»
/// и синхронизирует UI (тумблер) без риска цикла SetTheme → событие → SetTheme.
/// </summary>
public sealed class ThemeService : IDisposable
{
    private const string DefaultRegistryPath = "Software\\MonoOS";
    private const string RegistryValueName = "LastTheme";
    private const int DuplicateEventWindowMs = 500;

    private readonly string _registryPath;
    private FrameworkElement? _themeRoot;
    private DispatcherQueue? _dispatcherQueue;
    private UISettings? _uiSettings;
    private long _lastSystemThemeApplyTick;

    /// <param name="registryPath">
    /// Путь в HKCU для хранения темы. Параметр нужен тестам (свой путь —
    /// чтобы не трогать настройки пользователя); в приложении используется default.
    /// </param>
    public ThemeService(string? registryPath = null)
    {
        _registryPath = registryPath ?? DefaultRegistryPath;
    }

    /// <summary>Выбранный режим. Default означает «следовать системной».</summary>
    public Theme CurrentTheme { get; private set; } = Theme.Default;

    /// <summary>Тёмная ли тема фактически — с учётом системной, если выбран Default.</summary>
    public bool IsDarkThemeEffective()
        => CurrentTheme switch
        {
            Theme.Dark => true,
            Theme.Light => false,
            _ => IsSystemDark(),
        };

    /// <summary>Сменилась фактическая (эффективная) тема — даже в режиме Default.</summary>
    public event EventHandler<bool>? EffectiveThemeChanged;

    /// <summary>
    /// Загружает сохранённый режим; при отсутствии — учитывает режим высокой
    /// контрастности системы. Привязывает применение темы к корневому элементу
    /// и включает наблюдение за сменой системной темы.
    /// </summary>
    /// <param name="themeRoot">Корневой элемент применения темы.</param>
    /// <param name="dispatcherQueue">
    /// UI-диспетчер (DI, не глобальный захват: в тестах передаётся null —
    /// наблюдение за системной темой тогда отключено).
    /// </param>
    public void Initialize(FrameworkElement? themeRoot = null, DispatcherQueue? dispatcherQueue = null)
    {
        _themeRoot = themeRoot;
        _dispatcherQueue = dispatcherQueue;

        CurrentTheme = GetSavedTheme()
            ?? (IsSystemHighContrast() ? Theme.Dark : Theme.Default);

        ApplyCurrentTheme();
        StartWatchingSystemTheme();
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

        EffectiveThemeChanged?.Invoke(this, IsDarkThemeEffective());
    }

    /// <summary>Переключает Light/Dark. Если текущий режим Default — выбирает Dark.</summary>
    public void ToggleTheme()
        => SetTheme(CurrentTheme == Theme.Dark ? Theme.Light : Theme.Dark);

    public void Dispose()
    {
        StopWatchingSystemTheme();
    }

    // ================== Применение ==================

    private void ApplyCurrentTheme()
    {
        if (_themeRoot is null)
        {
            return;
        }

        // Default разрешаем явно в Light/Dark: так смена системной темы
        // детерминированно доезжает до дерева (не полагаемся на рантайм-поведение).
        _themeRoot.RequestedTheme = CurrentTheme switch
        {
            Theme.Light => ElementTheme.Light,
            Theme.Dark => ElementTheme.Dark,
            _ => IsSystemDark() ? ElementTheme.Dark : ElementTheme.Light,
        };
    }

    // ================== Системная тема ==================

    private static bool IsSystemDark()
    {
        try
        {
            // Background: тёмная тема → почти чёрный, светлая → белый.
            var background = new UISettings().GetColorValue(UIColorType.Background);
            return (background.R + background.G + background.B) < 384;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeService] System theme read failed: {ex.Message}");
            return false;
        }
    }

    private void StartWatchingSystemTheme()
    {
        // В тестах (не UI-поток) DispatcherQueue недоступен — наблюдение не нужно.
        if (_dispatcherQueue is null)
        {
            return;
        }

        try
        {
            _uiSettings = new UISettings();
            _uiSettings.ColorValuesChanged += OnColorValuesChanged;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ThemeService] UISettings subscription failed: {ex.Message}");
            _uiSettings = null;
        }
    }

    private void StopWatchingSystemTheme()
    {
        if (_uiSettings is not null)
        {
            _uiSettings.ColorValuesChanged -= OnColorValuesChanged;
            _uiSettings = null;
        }
    }

    /// <summary>
    /// Система шлёт ColorValuesChanged из фонового потока и часто дважды:
    /// диспетчеризуем на UI и применяем с защитой от дублей.
    /// </summary>
    private void OnColorValuesChanged(UISettings sender, object args)
    {
        _dispatcherQueue?.TryEnqueue(() =>
        {
            var now = Environment.TickCount64;
            if (now - _lastSystemThemeApplyTick < DuplicateEventWindowMs)
            {
                return;
            }
            _lastSystemThemeApplyTick = now;

            // Живое переключение работает в режиме Default; ручные режимы
            // пользователь меняет сознательно.
            if (CurrentTheme == Theme.Default)
            {
                ApplyCurrentTheme();
                EffectiveThemeChanged?.Invoke(this, IsDarkThemeEffective());
            }
        });
    }

    // ================== Высокая контрастность ==================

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

    // ================== Реестр ==================

    /// <returns>Сохранённый режим или null, если его нет/не удалось прочитать.</returns>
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
