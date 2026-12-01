using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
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
    private readonly AudioService _audio;
    private readonly NetworkStatusService _network;

    /// <summary>Сессия встроенных приложений (Stage 10.1): их нет среди окон Win32.</summary>
    private readonly Core.MonoAppSession _appSession;

    /// <summary>Подавляет применение темы при программной установке начального значения.</summary>
    private bool _suppressThemeApply;
    private int _stripRevision;

    public TaskbarViewModel(
        ClockService clock,
        ThemeService themeService,
        WindowMonitorService windowMonitor,
        WindowActionsService windowActions,
        DockService dock,
        AudioService audio,
        NetworkStatusService network,
        Core.MonoAppSession appSession)
    {
        _clock = clock;
        _themeService = themeService;
        _windowMonitor = windowMonitor;
        _windowActions = windowActions;
        _dock = dock;
        _audio = audio;
        _network = network;
        _appSession = appSession;

        // Открытие/закрытие встроенного приложения — перестроить полосу дока:
        // такие приложения не окна Win32, монитор окон их не увидит.
        _appSession.Changed += (_, _) => RefreshDock();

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

        // Safe Mode (Stage 8.3.4): индикатор из RecoveryService.
        var recovery = App.Services.GetRequiredService<RecoveryService>();
        ApplySafeMode(recovery.SafeModeActive);
        recovery.SafeModeChanged += (_, active) => ApplySafeMode(active);
    }

    private void ApplySafeMode(bool active)
    {
        IsSafeMode = active;
        SafeModeVisibility = active ? Visibility.Visible : Visibility.Collapsed;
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

    // ================== Системный трей (Stage 7.5) ==================

    /// <summary>Громкость 0..100 (обновляется тиком часов и слайдером).</summary>
    [ObservableProperty]
    public partial int VolumePercent { get; set; }

    /// <summary>Глиф громкости Segoe MDL2 (mute/тихо/громко).</summary>
    [ObservableProperty]
    public partial string VolumeGlyph { get; set; } = "\uE74F";

    /// <summary>Звук выключен. Двусторонне связан с переключателем в флайауте.</summary>
    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    /// <summary>Текст состояния сети (флайаут/подсказка).</summary>
    [ObservableProperty]
    public partial string NetworkText { get; set; } = "Нет подключения к сети";

    /// <summary>Глиф сети (Wi-Fi/Ethernet).</summary>
    [ObservableProperty]
    public partial string NetworkGlyph { get; set; } = "\uE701";

    /// <summary>Язык активной раскладки («ENG»/«РУС»…).</summary>
    [ObservableProperty]
    public partial string LanguageText { get; set; } = string.Empty;

    // ================== Safe Mode (Stage 8.3.4) ==================

    /// <summary>Индикатор безопасного режима (сессия не восстанавливается).</summary>
    [ObservableProperty]
    public partial bool IsSafeMode { get; set; }

    /// <summary>Видимость чипа SAFE и пункта меню.</summary>
    [ObservableProperty]
    public partial Visibility SafeModeVisibility { get; set; } = Visibility.Collapsed;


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
    /// Клик по элементу дока: закрепление без окна → запуск; живое окно →
    /// активное сворачивается, остальные на передний план; активное встроенное
    /// приложение Mono → свернуть в Dock (Stage 11.2).
    /// </summary>
    [RelayCommand]
    private void ActivateOrMinimize(DockChipItem? chip)
    {
        if (chip is null)
        {
            return;
        }

        // Встроенное приложение Mono: активно → свернуть, иначе открыть/восстановить.
        if (chip.IsMonoApp)
        {
            if (chip.IsActive)
            {
                WeakReferenceMessenger.Default.Send(
                    new Messages.MinimizeMonoAppMessage(chip.LaunchPath));
            }
            else
            {
                WeakReferenceMessenger.Default.Send(
                    new Messages.OpenMonoAppMessage(chip.LaunchPath));
            }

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
            // Встроенное приложение Mono (Stage 9.2) открывается в оболочке.
            if (chip.IsMonoApp)
            {
                WeakReferenceMessenger.Default.Send(
                    new Messages.OpenMonoAppMessage(chip.LaunchPath));
                StatusText = string.Empty;
                return;
            }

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

    /// <summary>Закрыть окно (встроенное приложение Mono — закрыть страницу).</summary>
    [RelayCommand]
    private void CloseWindow(DockChipItem? chip)
    {
        if (chip is null)
        {
            return;
        }

        if (chip.IsMonoApp)
        {
            WeakReferenceMessenger.Default.Send(
                new Messages.CloseMonoAppMessage(chip.LaunchPath));
            return;
        }

        if (chip.WindowKey is { } hwnd)
        {
            _windowActions.Close(hwnd);
        }
    }

    /// <summary>Свернуть окно (встроенное приложение Mono — убрать в Dock).</summary>
    [RelayCommand]
    private void MinimizeWindow(DockChipItem? chip)
    {
        if (chip is null)
        {
            return;
        }

        if (chip.IsMonoApp)
        {
            WeakReferenceMessenger.Default.Send(
                new Messages.MinimizeMonoAppMessage(chip.LaunchPath));
            return;
        }

        if (chip.WindowKey is { } hwnd)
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

    partial void OnIsMutedChanged(bool value)
    {
        _audio.SetMuted(value);
        VolumeGlyph = Core.TrayIndicators.VolumeGlyph(value, VolumePercent);
    }

    /// <summary>Установить громкость из флайаута (слайдер).</summary>
    public void SetVolumePercent(int percent)
    {
        VolumePercent = Core.TrayIndicators.NormalizePercent(percent);
        _audio.SetVolumePercent(VolumePercent);
        VolumeGlyph = Core.TrayIndicators.VolumeGlyph(IsMuted, VolumePercent);
    }

    private void UpdateFromClock(DateTime now)
    {
        CurrentTime = MonoTimeFormatter.ToShortTime(now);
        CurrentDate = MonoTimeFormatter.ToNumericDate(now);
        RefreshTray();
    }

    /// <summary>
    /// Трей: громкость, сеть и язык активного окна опрашиваются раз в секунду —
    /// без системных колбэков; сбои не должны влиять на часы и док.
    /// </summary>
    private void RefreshTray()
    {
        try
        {
            var audio = _audio.GetState();
            VolumePercent = audio.VolumePercent;
            if (IsMuted != audio.IsMuted)
            {
                IsMuted = audio.IsMuted;
            }
            else
            {
                VolumeGlyph = Core.TrayIndicators.VolumeGlyph(audio.IsMuted, audio.VolumePercent);
            }
        }
        catch (Exception)
        {
            // Нет аудиоустройства — индикатор остаётся в последнем состоянии.
        }

        try
        {
            var net = _network.GetStatus();
            NetworkText = Core.TrayIndicators.FormatNetwork(
                net.Connected, net.HasInternet, net.ProfileName);
            NetworkGlyph = Core.TrayIndicators.NetworkGlyph(net.IsWlan);
        }
        catch (Exception)
        {
        }

        try
        {
            LanguageText = Core.TrayIndicators.FormatLanguageTag(
                Platform.KeyboardLayoutInterop.GetForegroundLayout());
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Пересборка полосы из закреплений и живых окон.</summary>
    /// <summary>
    /// Немедленная перестройка полосы дока. Нужна после закрепления из
    /// лаунчера: оконных событий в этот момент не происходит, поэтому без
    /// явного вызова чип появлялся бы только при следующем изменении окон.
    /// </summary>
    public void RefreshDock() => _ = RebuildStripAsync();

    private async System.Threading.Tasks.Task RebuildStripAsync()
    {
        var revision = System.Threading.Interlocked.Increment(ref _stripRevision);
        try
        {
            var strip = await _dock.BuildStripAsync(
                _windowMonitor.Windows, _windowMonitor.ForegroundKey);

            if (revision == System.Threading.Volatile.Read(ref _stripRevision))
            {
                Windows = new ObservableCollection<DockChipItem>(
                    strip.Select(item => new DockChipItem(item)));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Taskbar] strip rebuild failed: {ex.Message}");
        }
    }
}
