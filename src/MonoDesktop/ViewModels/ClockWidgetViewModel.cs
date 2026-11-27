using System;
using CommunityToolkit.Mvvm.ComponentModel;
using MonoDesktop.Core;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel виджета часов на рабочем столе: MonoDisplay «HH:mm» + длинная дата.</summary>
public partial class ClockWidgetViewModel : ObservableObject
{
    private readonly ClockService _clock;

    public ClockWidgetViewModel(ClockService clock)
    {
        _clock = clock;
        _clock.Ticked += UpdateFromClock;
        UpdateFromClock(_clock.Now);
    }

    /// <summary>Крупное время «HH:mm».</summary>
    [ObservableProperty]
    public partial string Time { get; set; }

    /// <summary>Длинная дата «пятница, 27 ноября».</summary>
    [ObservableProperty]
    public partial string LongDate { get; set; }

    private void UpdateFromClock(DateTime now)
    {
        Time = MonoTimeFormatter.ToShortTime(now);
        LongDate = MonoTimeFormatter.ToLongDate(now);
    }
}
