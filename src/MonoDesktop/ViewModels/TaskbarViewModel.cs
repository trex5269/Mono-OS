using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MonoDesktop.Core;
using MonoDesktop.Messages;
using MonoDesktop.Models;
using MonoDesktop.Platform;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel панели задач: часы, темы, меню, полоса дока (закрепления + окна).</summary>
public partial class TaskbarViewModel : ObservableObject
{
    private readonly ClockService _clock;
    private readonly ThemeService _themeService;
    private readonly WindowMonitorService _windowMonitor;
    private readonly WindowActionsService _windowActions;
    private readonly DockService _dock;

    /// <summary>Подавляет применение темы при программной установке начального значения.</summary>
    private bool _suppressThemeApply;

    public TaskbarViewModel(
        ClockService clock,
        ThemeService themeService,
        WindowMonitorService windowMonitor,
        WindowActionsService windowActions,
        DockService dock)
    {
        _clock = clock;
        _themeService = themeService;
        _windowMonitor = windowMonitor;
        _windowActions = windowActions;
        _dock = dock;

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

        // Полоса дока: пересборка при изменении окон и фокуса.
        _windowMonitor.WindowsChanged += _ => OnWindowsChanged();
        _windowMonitor.ForegroundChanged += _ => OnForegroundChanged();
    }

    private async void OnWindowsChanged()
        => await RebuildStripAsync();

    private async void OnForegroundChanged()
        => await RebuildStripAsync();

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

    /// <summary>Элементы полосы дока (закреплённые + окна).</summary>
    [ObservableProperty]
    public partial ObservableCollection<DockChipItem> Windows { get; set; }
        = new();

    /// <summary>Статусная строка дока (ошибки запуска, закрепление).</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Синхронизирует положение тумблера с эффективной темой (без применения).</summary>
    public void Initialize()
    {
        // Запуск мониторинга открытых окон (UI-поток, таймер снапшотов).
        _windowMonitor.Initialize();

        _suppressThemeApply = true;
        IsDarkTheme = _themeService.IsDarkThemeEffective();
        ThemeCaption = IsDarkTheme ? "Dark" : "Light";
        _suppressThemeApply = false;

        _ = RebuildStripAsync();
    }

    /// <summary>Переключить полноэкранный/оконный режим (решает окно, состояние вернётся сообщением).</summary>
    [RelayCommand]
    private void ToggleFullScreen()
        => WeakReferenceMessenger.Default.Send(new ToggleFullScreenRequest());

    /// <summary>
    /// Клик по элементу дока: закрепление без окна → запуск;
    /// живое окно → активное сворачивается, остальные на передний план.
    /// </summary>
    [RelayCommand]
    private void ActivateOrMinimize(DockChipItem? chip)
    {
        if (chip is null)
        {
            return;
        }

        if (chip.WindowKey is null)
        {
            _ = LaunchAsync(chip);
            return;
        }

        _windowActions.FocusOrMinimize(chip.WindowKey.Value, _windowMonitor.ForegroundKey);
    }

    /// <summary>Запуск закреплённого/любого элемента.</summary>
    public async System.Threading.Tasks.Task LaunchAsync(DockChipItem chip)
    {
        try
        {
            var ok = await AppLauncher.LaunchAsync("Shell", chip.LaunchPath);
            StatusText = ok ? string.Empty : $"Не удалось запустить «{chip.Name}».";
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка запуска: {ex.Message}";
        }
    }

    /// <summary>Закрепить живое приложение.</summary>
    public void PinRunning(DockChipItem chip)
    {
        try
        {
            _dock.Pin(chip.LaunchPath);
            StatusText = $"Закреплено: {chip.Name}";
            _ = RebuildStripAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }

    /// <summary>Открепить приложение.</summary>
    public void Unpin(DockChipItem chip)
    {
        try
        {
            _dock.Unpin(chip.LaunchPath);
            StatusText = $"Откреплено: {chip.Name}";
            _ = RebuildStripAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }

    /// <summary>Закрыть окно.</summary>
    [RelayCommand]
    private void CloseWindow(DockChipItem? chip)
    {
        if (chip?.WindowKey is { } hwnd)
        {
            _windowActions.Close(hwnd);
        }
    }

    /// <summary>Свернуть окно.</summary>
    [RelayCommand]
    private void MinimizeWindow(DockChipItem? chip)
    {
        if (chip?.WindowKey is { } hwnd)
        {
            _windowActions.Minimize(hwnd);
        }
    }

    /// <summary>Развернуть окно.</summary>
    [RelayCommand]
    private void MaximizeWindow(DockChipItem? chip)
    {
        if (chip?.WindowKey is { } hwnd)
        {
            _windowActions.Maximize(hwnd);
        }
    }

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

    /// <summary>Пересборка полосы из закреплений и живых окон.</summary>
    private async System.Threading.Tasks.Task RebuildStripAsync()
    {
        try
        {
            var strip = await _dock.BuildStripAsync(
                _windowMonitor.Windows, _windowMonitor.ForegroundKey);

            Windows = new ObservableCollection<DockChipItem>(
                strip.Select(item => new DockChipItem(item)));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Taskbar] strip rebuild failed: {ex.Message}");
        }
    }
}
