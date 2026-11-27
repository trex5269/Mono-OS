using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MonoDesktop.Core;
using MonoDesktop.Messages;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel панели задач: часы, переключение темы, старт-меню.</summary>
public partial class TaskbarViewModel : ObservableObject
{
    private readonly ClockService _clock;
    private readonly ThemeService _themeService;

    /// <summary>Подавляет применение темы при программной установке начального значения.</summary>
    private bool _suppressThemeApply;

    public TaskbarViewModel(ClockService clock, ThemeService themeService)
    {
        _clock = clock;
        _themeService = themeService;

        // Синхронизируем тумблер с ФАКТИЧЕСКОЙ темой (в т.ч. при живой смене
        // системной в режиме Default). Подавляем применение, чтобы не зациклить
        // EffectiveThemeChanged → IsDarkTheme → SetTheme.
        _themeService.EffectiveThemeChanged += (_, isDark) =>
        {
            _suppressThemeApply = true;
            IsDarkTheme = isDark;
            ThemeCaption = isDark ? "Dark" : "Light";
            _suppressThemeApply = false;
        };

        // Синхронизируем пункт меню с реальным состоянием окна (окно шлёт при смене).
        WeakReferenceMessenger.Default.Register<FullScreenChangedMessage>(
            this, (recipient, message) =>
                ((TaskbarViewModel)recipient).FullScreenMenuText =
                    message.IsFullScreen
                        ? "Выйти из полноэкранного режима"
                        : "Войти в полноэкранный режим");

        // Часы: один общий ClockService на всё приложение.
        _clock.Ticked += UpdateFromClock;
        UpdateFromClock(_clock.Now);
    }

    /// <summary>Текущее время «HH:mm».</summary>
    [ObservableProperty]
    public partial string CurrentTime { get; set; }

    /// <summary>Текущая дата «dd.MM.yyyy».</summary>
    [ObservableProperty]
    public partial string CurrentDate { get; set; }

    /// <summary>Тёмная тема включена. Двусторонне связан с MonoSwitch в панели задач.</summary>
    [ObservableProperty]
    public partial bool IsDarkTheme { get; set; }

    /// <summary>Подпись у переключателя темы: «Dark»/«Light».</summary>
    [ObservableProperty]
    public partial string ThemeCaption { get; set; } = "Light";

    /// <summary>Текст пункта меню переключения полноэкранного режима.</summary>
    [ObservableProperty]
    public partial string FullScreenMenuText { get; set; } = "Выйти из полноэкранного режима";

    /// <summary>Синхронизирует положение тумблера с эффективной темой (без применения).</summary>
    public void Initialize()
    {
        _suppressThemeApply = true;
        IsDarkTheme = _themeService.IsDarkThemeEffective();
        ThemeCaption = IsDarkTheme ? "Dark" : "Light";
        _suppressThemeApply = false;
    }

    /// <summary>Переключить полноэкранный/оконный режим (решает окно, состояние вернётся сообщением).</summary>
    [RelayCommand]
    private void ToggleFullScreen()
        => WeakReferenceMessenger.Default.Send(new ToggleFullScreenRequest());

    partial void OnIsDarkThemeChanged(bool value)
    {
        if (!_suppressThemeApply)
        {
            _themeService.SetTheme(value ? Theme.Dark : Theme.Light);
        }
    }

    private void UpdateFromClock(DateTime now)
    {
        CurrentTime = MonoTimeFormatter.ToShortTime(now);
        CurrentDate = MonoTimeFormatter.ToNumericDate(now);
    }
}
