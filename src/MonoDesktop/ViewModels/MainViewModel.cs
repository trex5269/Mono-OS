using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel главной страницы рабочего стола.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly ThemeService _themeService;

    /// <summary>Подавляет применение темы при программной установке начального значения.</summary>
    private bool _suppressThemeApply;

    public MainViewModel(ThemeService themeService)
    {
        _themeService = themeService;

        // Синхронизируем тумблер, если тема изменилась мимо свойства (например, ToggleTheme).
        _themeService.ThemeChanged += (_, theme) => IsDarkTheme = theme == Theme.Dark;
    }

    /// <summary>Общее состояние приложения.</summary>
    public AppState State { get; } = new();

    /// <summary>Тёмная тема включена. Двусторонне связан с ToggleSwitch на MainPage.</summary>
    [ObservableProperty]
    public partial bool IsDarkTheme { get; set; }

    [RelayCommand]
    private void SetLightTheme() => IsDarkTheme = false;

    [RelayCommand]
    private void SetDarkTheme() => IsDarkTheme = true;

    /// <summary>
    /// Инициализация при создании страницы. Тема не применяется: начальное положение
    /// тумблера лишь отражает эффективную тему и не «конвертирует» Default в явную Light/Dark.
    /// </summary>
    public void Initialize()
    {
        _suppressThemeApply = true;
        IsDarkTheme = _themeService.IsDarkThemeEffective();
        _suppressThemeApply = false;

        State.Initialize();
    }

    partial void OnIsDarkThemeChanged(bool value)
    {
        if (!_suppressThemeApply)
        {
            _themeService.SetTheme(value ? Theme.Dark : Theme.Light);
        }
    }
}
