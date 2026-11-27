using System;
using System.ComponentModel;
using Microsoft.UI.Dispatching;

namespace MonoDesktop.Services;

/// <summary>
/// Единый источник времени приложения: один таймер на все часы (док, виджет стола).
/// WinUI-зависимость только в Initialize (DispatcherQueue); форматирование — вне
/// этого класса (<see cref="MonoDesktop.Core.MonoTimeFormatter"/>), чтобы логика
/// оставалась тестируемой.
/// </summary>
public sealed class ClockService : INotifyPropertyChanged
{
    private DispatcherQueueTimer? _timer;

    /// <summary>Текущий момент (обновляется раз в секунду).</summary>
    public DateTime Now { get; private set; } = DateTime.Now;

    /// <summary>Вызывается при каждом тике с новым значением <see cref="Now"/>.</summary>
    public event Action<DateTime>? Ticked;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Запускает таймер на текущем UI-потоке. Идемпотентно: повторный вызов
    /// обновляет <see cref="Now"/> и не создаёт второй таймер.
    /// </summary>
    public void Initialize()
    {
        UpdateNow();

        if (_timer is not null)
        {
            return;
        }

        var dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        if (dispatcherQueue is null)
        {
            // Initialize вызывается не с UI-потока — таймер не завести.
            return;
        }

        _timer = dispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => UpdateNow();
        _timer.Start();
    }

    private void UpdateNow()
    {
        Now = DateTime.Now;
        Ticked?.Invoke(Now);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Now)));
    }
}
