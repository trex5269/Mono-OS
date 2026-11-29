using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>
/// Панель быстрых настроек и календаря (Stage 9.5). Все значения берутся из
/// реальных сервисов (WASAPI, сеть, раскладка, тема); недоступные действия
/// помечены честно и не притворяются работающими.
/// </summary>
public partial class QuickSettingsViewModel : ObservableObject
{
    private readonly AudioService _audio;
    private readonly NetworkStatusService _network;
    private readonly ThemeService _theme;
    private readonly ClockService _clock;

    public QuickSettingsViewModel(
        AudioService audio,
        NetworkStatusService network,
        ThemeService theme,
        ClockService clock)
    {
        _audio = audio;
        _network = network;
        _theme = theme;
        _clock = clock;

        Refresh();
    }

    /// <summary>Пункты быстрых настроек.</summary>
    public ObservableCollection<QuickSettingItem> Items { get; } = new();

    /// <summary>Дни календаря (42 ячейки).</summary>
    public ObservableCollection<CalendarDay> CalendarDays { get; } = new();

    /// <summary>Заголовки дней недели (пн..вс).</summary>
    public ObservableCollection<string> WeekdayHeaders { get; } =
        new(CalendarLogic.WeekdayHeaders);

    /// <summary>Заголовок месяца «ноябрь 2026».</summary>
    [ObservableProperty]
    public partial string MonthTitle { get; set; } = string.Empty;

    /// <summary>Полная текущая дата для шапки панели.</summary>
    [ObservableProperty]
    public partial string TodayText { get; set; } = string.Empty;

    /// <summary>Крупное время.</summary>
    [ObservableProperty]
    public partial string TimeText { get; set; } = string.Empty;

    /// <summary>Громкость 0..100 (двусторонне со слайдером).</summary>
    [ObservableProperty]
    public partial int VolumePercent { get; set; }

    /// <summary>Звук выключен.</summary>
    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    /// <summary>Пояснение последнего действия/недоступности.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Отображаемый месяц календаря (навигация стрелками).</summary>
    [ObservableProperty]
    public partial string CalendarMonthTitle { get; set; } = string.Empty;

    private DateTime _calendarMonth = DateTime.Today;

    /// <summary>Читает реальные значения и перестраивает пункты.</summary>
    public void Refresh()
    {
        try
        {
            var audio = _audio.GetState();
            VolumePercent = audio.VolumePercent;
            IsMuted = audio.IsMuted;
        }
        catch (Exception)
        {
            // Аудиоустройство недоступно — значения остаются прежними.
        }

        var now = _clock.Now;
        TimeText = MonoTimeFormatter.ToShortTime(now);
        TodayText = CalendarLogic.FullDateText(now);
        _calendarMonth = new DateTime(now.Year, now.Month, 1);
        RebuildCalendar(now);

        RefreshItemsOnly();
    }

    /// <summary>Текст состояния сети из сервиса (реальные данные).</summary>
    private string NetworkText
    {
        get
        {
            try
            {
                var net = _network.GetStatus();
                return Core.TrayIndicators.FormatNetwork(
                    net.Connected, net.HasInternet, net.ProfileName);
            }
            catch (Exception)
            {
                return "Нет подключения к сети";
            }
        }
    }

    /// <summary>Текущая раскладка из активного окна.</summary>
    private string LanguageText
    {
        get
        {
            try
            {
                return Core.TrayIndicators.FormatLanguageTag(
                    Platform.KeyboardLayoutInterop.GetForegroundLayout());
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }

    /// <summary>Применяет громкость (реальное изменение через WASAPI).</summary>
    public void ApplyVolume(int percent)
    {
        VolumePercent = Math.Clamp(percent, 0, 100);
        try
        {
            _audio.SetVolumePercent(VolumePercent);
            StatusText = $"Громкость: {VolumePercent}%";
            RefreshItemsOnly();
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось изменить громкость: {ex.Message}";
        }
    }

    /// <summary>Переключает «без звука».</summary>
    [RelayCommand]
    private void ToggleMute()
    {
        try
        {
            var target = !IsMuted;
            _audio.SetMuted(target);
            IsMuted = _audio.GetState().IsMuted;
            StatusText = IsMuted ? "Звук выключен" : "Звук включён";
            RefreshItemsOnly();
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось переключить звук: {ex.Message}";
        }
    }

    /// <summary>
    /// Клик по плитке быстрой настройки. Доступные действия выполняются,
    /// недоступные честно объясняют причину (без имитации работы).
    /// </summary>
    [RelayCommand]
    private void Activate(QuickSettingItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (!item.IsAvailable)
        {
            StatusText = item.UnavailableReason;
            return;
        }

        switch (item.Id)
        {
            case QuickSettingsBuilder.VolumeId:
                StatusText = IsMuted ? "Звук выключен — включите тумблером" : $"Громкость: {VolumePercent}%";
                break;

            case QuickSettingsBuilder.NetworkId:
                StatusText = NetworkText;
                break;

            case QuickSettingsBuilder.LanguageId:
                SwitchLanguage();
                break;

            case QuickSettingsBuilder.ThemeId:
                // Реальная смена темы: сохраняется в реестр, применяется к окну.
                _theme.SetTheme(_theme.IsDarkThemeEffective()
                    ? Models.Theme.Light
                    : Models.Theme.Dark);
                StatusText = _theme.IsDarkThemeEffective() ? "Тёмная тема" : "Светлая тема";
                RefreshItemsOnly();
                break;
        }
    }

    [RelayCommand]
    private void PreviousMonth()
    {
        _calendarMonth = CalendarLogic.PreviousMonth(_calendarMonth);
        RebuildCalendar(DateTime.Today);
    }

    [RelayCommand]
    private void NextMonth()
    {
        _calendarMonth = CalendarLogic.NextMonth(_calendarMonth);
        RebuildCalendar(DateTime.Today);
    }

    [RelayCommand]
    private void GoToCurrentMonth()
    {
        _calendarMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        RebuildCalendar(DateTime.Today);
    }

    private void RebuildCalendar(DateTime today)
    {
        CalendarMonthTitle = CalendarLogic.MonthTitle(_calendarMonth);
        CalendarDays.Clear();
        foreach (var day in CalendarLogic.BuildMonth(_calendarMonth, today))
        {
            CalendarDays.Add(day);
        }
    }

    /// <summary>
    /// Реальное переключение раскладки активного окна: Windows получает
    /// WM_INPUTLANGCHANGEREQUEST и меняет язык штатно. Если системная операция
    /// не удалась — пользователь видит честный статус, а не «фиктивную» смену.
    /// </summary>
    private void SwitchLanguage()
    {
        try
        {
            var layouts = Platform.KeyboardLayoutInterop.GetInstalledLayouts();
            if (layouts.Count < 2)
            {
                StatusText = layouts.Count == 0
                    ? "Не удалось получить список раскладок Windows."
                    : "В системе установлена только одна раскладка.";
                RefreshItemsOnly();
                return;
            }

            var current = Platform.KeyboardLayoutInterop.GetForegroundLayout();
            var next = Platform.KeyboardLayoutInterop.GetNextLayout(current);

            if (next is null)
            {
                StatusText = "Нет доступной раскладки для переключения.";
                return;
            }

            var requested = Platform.KeyboardLayoutInterop.Activate(next.Value);

            // Небольшая пауза не нужна: WM_INPUTLANGCHANGEREQUEST обрабатывается
            // синхронно в целевом окне, но перечитываем состояние после запроса.
            var actual = Platform.KeyboardLayoutInterop.GetForegroundLayout();
            RefreshItemsOnly();

            if (!requested)
            {
                StatusText = "Windows отклонила переключение раскладки.";
                return;
            }

            var actualTag = Core.TrayIndicators.FormatLanguageTag(actual);
            var nextTag = Core.TrayIndicators.FormatLanguageTag(next.Value);

            StatusText = actualTag == nextTag
                ? $"Раскладка: {actualTag}"
                : $"Запрос отправлен. Раскладка: {(string.IsNullOrEmpty(actualTag) ? "—" : actualTag)}";
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка переключения раскладки: {ex.Message}";
        }
    }

    /// <summary>Обновляет тексты плиток без пересоздания календаря.</summary>
    private void RefreshItemsOnly()
    {
        var items = QuickSettingsBuilder.Build(
            VolumePercent,
            IsMuted,
            NetworkText,
            LanguageText,
            _theme.IsDarkThemeEffective());

        Items.Clear();
        foreach (var item in items)
        {
            Items.Add(item);
        }

        TimeText = MonoTimeFormatter.ToShortTime(_clock.Now);
    }
}
