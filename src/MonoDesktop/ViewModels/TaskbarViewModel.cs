using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MonoDesktop.Core;
using MonoDesktop.Messages;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel панели задач: часы, темы, старт-меню, полоса окон.</summary>
public partial class TaskbarViewModel : ObservableObject
{
    private readonly ClockService _clock;
    private readonly ThemeService _themeService;
    private readonly WindowMonitorService _windowMonitor;
    private readonly WindowActionsService _windowActions;

    /// <summary>Подавляет применение темы при программной установке начального значения.</summary>
    private bool _suppressThemeApply;

    public TaskbarViewModel(
        ClockService clock,
        ThemeService themeService,
        WindowMonitorService windowMonitor,
        WindowActionsService windowActions)
    {
        _clock = clock;
        _themeService = themeService;
        _windowMonitor = windowMonitor;
        _windowActions = windowActions;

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

        // Полоса окон: живой список + подсветка активного.
        _windowMonitor.WindowsChanged += windows =>
        {
            var previous = Windows.ToDictionary(w => w.Hwnd, w => w);
            Windows = new ObservableCollection<TaskbarWindowItem>(
                windows.Select(w =>
                {
                    var item = new TaskbarWindowItem(w.Hwnd, w.Title, w.IconPath);
                    if (previous.TryGetValue(w.Hwnd, out var old))
                    {
                        item.IsActive = old.IsActive;
                    }

                    return item;
                }));
            SyncActive(Windows, _windowMonitor.ForegroundKey);
        };

        _windowMonitor.ForegroundChanged += _ =>
            SyncActive(Windows, _windowMonitor.ForegroundKey);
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

    /// <summary>Открытые окна для полосы в доке.</summary>
    [ObservableProperty]
    public partial ObservableCollection<TaskbarWindowItem> Windows { get; set; }
        = new();

    /// <summary>Синхронизирует положение тумблера с эффективной темой (без применения).</summary>
    public void Initialize()
    {
        // Запуск мониторинга открытых окон (UI-поток, таймер снапшотов).
        _windowMonitor.Initialize();

        _suppressThemeApply = true;
        IsDarkTheme = _themeService.IsDarkThemeEffective();
        ThemeCaption = IsDarkTheme ? "Dark" : "Light";
        _suppressThemeApply = false;
    }

    /// <summary>Переключить полноэкранный/оконный режим (решает окно, состояние вернётся сообщением).</summary>
    [RelayCommand]
    private void ToggleFullScreen()
        => WeakReferenceMessenger.Default.Send(new ToggleFullScreenRequest());

    /// <summary>Клик по кнопке окна: активное → свернуть; любое другое → на передний план.</summary>
    [RelayCommand]
    private void ActivateOrMinimize(TaskbarWindowItem? window)
    {
        if (window is not null)
        {
            _windowActions.FocusOrMinimize(window.Hwnd, _windowMonitor.ForegroundKey);
        }
    }

    partial void OnIsDarkThemeChanged(bool value)
    {
        if (!_suppressThemeApply)
        {
            _themeService.SetTheme(value ? Theme.Dark : Theme.Light);
        }
    }

    [RelayCommand]
    private void MinimizeWindow(TaskbarWindowItem? window)
    {
        if (window is not null)
        {
            _windowActions.Minimize(window.Hwnd);
        }
    }

    [RelayCommand]
    private void MaximizeWindow(TaskbarWindowItem? window)
    {
        if (window is not null)
        {
            _windowActions.Maximize(window.Hwnd);
        }
    }

    [RelayCommand]
    private void CloseWindow(TaskbarWindowItem? window)
    {
        if (window is not null)
        {
            _windowActions.Close(window.Hwnd);
        }
    }

    /// <summary>Подсветка активного окна: только один чип за раз.</summary>
    private void SyncActive(ObservableCollection<TaskbarWindowItem> items, long foregroundKey)
    {
        foreach (var item in items)
        {
            item.IsActive = item.Hwnd.ToInt64() == foregroundKey;
        }
    }

    private void UpdateFromClock(DateTime now)
    {
        CurrentTime = MonoTimeFormatter.ToShortTime(now);
        CurrentDate = MonoTimeFormatter.ToNumericDate(now);
    }
}
