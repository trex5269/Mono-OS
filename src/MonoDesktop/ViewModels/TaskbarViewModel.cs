using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Dispatching;
using MonoDesktop.Messages;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel панели задач: часы, переключение темы, старт-меню.</summary>
public partial class TaskbarViewModel : ObservableObject
{
    private readonly ThemeService _themeService;
    private DispatcherQueueTimer? _clockTimer;

    /// <summary>Подавляет применение темы при программной установке начального значения.</summary>
    private bool _suppressThemeApply;

    public TaskbarViewModel(ThemeService themeService)
    {
        _themeService = themeService;

        _themeService.ThemeChanged += (_, theme) => IsDarkTheme = theme == Theme.Dark;

        // Синхронизируем пункт меню с реальным состоянием окна (окно шлёт при смене).
        WeakReferenceMessenger.Default.Register<FullScreenChangedMessage>(
            this, (recipient, message) =>
                ((TaskbarViewModel)recipient).FullScreenMenuText =
                    message.IsFullScreen
                        ? "Выйти из полноэкранного режима"
                        : "Войти в полноэкранный режим");

        CurrentTime = "--:--";
        CurrentDate = string.Empty;
    }

    /// <summary>Текущее время (обновляется раз в секунду).</summary>
    [ObservableProperty]
    public partial string CurrentTime { get; set; }

    /// <summary>Текущая дата.</summary>
    [ObservableProperty]
    public partial string CurrentDate { get; set; }

    /// <summary>Тёмная тема включена. Двусторонне связан с ToggleSwitch в панели задач.</summary>
    [ObservableProperty]
    public partial bool IsDarkTheme { get; set; }

    /// <summary>Текст пункта меню переключения полноэкранного режима.</summary>
    [ObservableProperty]
    public partial string FullScreenMenuText { get; set; } = "Выйти из полноэкранного режима";

    /// <summary>Инициализация: положение тумблера темы и запуск таймера часов.</summary>
    public void Initialize(DispatcherQueue dispatcherQueue)
    {
        _suppressThemeApply = true;
        IsDarkTheme = _themeService.IsDarkThemeEffective();
        _suppressThemeApply = false;

        UpdateClock();
        _clockTimer = dispatcherQueue.CreateTimer();
        _clockTimer.Interval = TimeSpan.FromSeconds(1);
        _clockTimer.Tick += (_, _) => UpdateClock();
        _clockTimer.Start();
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

    private void UpdateClock()
    {
        var now = DateTime.Now;
        CurrentTime = now.ToString("HH:mm");
        CurrentDate = now.ToString("dd.MM.yyyy");
    }
}
