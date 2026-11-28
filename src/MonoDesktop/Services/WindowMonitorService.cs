using System;
using System.Collections.Generic;
using Microsoft.UI.Dispatching;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using MonoDesktop.Core;
using MonoDesktop.Platform;

namespace MonoDesktop.Services;

/// <summary>
/// Живой список открытых окон: снапшот → фильтр → diff, каждые 1,5 с
/// (Timer на UI-потоке; снапшот в фоне). Публикует события для дока/свитчера.
/// </summary>
public sealed class WindowMonitorService : IDisposable
{
    private const int SnapshotIntervalMs = 1500;

    private readonly IconCache _iconCache = new();

    private DispatcherQueueTimer? _timer;
    private DispatcherQueue? _dispatcherQueue;
    private List<WindowInfo> _windows = new();
    private int _updating;

    /// <summary>Текущий отфильтрованный список окон.</summary>
    public IReadOnlyList<WindowInfo> Windows => _windows;

    /// <summary>Окно в фокусе (hwnd) или null.</summary>
    public long ForegroundKey { get; private set; }

    /// <summary>Список окон изменился (на UI-потоке).</summary>
    public event Action<IReadOnlyList<WindowInfo>>? WindowsChanged;

    /// <summary>Сменилось окно переднего плана (на UI-потоке).</summary>
    public event Action<long>? ForegroundChanged;

    /// <summary>Запуск мониторинга на UI-потоке. Идемпотентно.</summary>
    public void Initialize()
    {
        if (_timer is not null)
        {
            RefreshNow();
            return;
        }

        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        if (_dispatcherQueue is null)
        {
            return;
        }

        RefreshNow();

        _timer = _dispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(SnapshotIntervalMs);
        _timer.Tick += (_, _) => RefreshNow();
        _timer.Start();
    }

    /// <summary>Немедленный снапшот и рассылка изменений (UI-поток).</summary>
    public void RefreshNow()
    {
        // Защита от наложения снапшотов.
        if (Interlocked.Exchange(ref _updating, 1) == 1)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var ownProcessName = GetOwnProcessName();
                var candidates = WindowInterop.GetCandidates(ownProcessName);

                var windows = candidates
                    .Where(c => WindowFilterRules.ShouldShow(c, ownProcessName))
                    .Select(c =>
                    {
                        // Иконка извлекается один раз на exe и кэшируется на диске.
                        var iconPath = _iconCache.GetPathForExe(c.ExePath)
                            ?? string.Empty;
                        return new WindowInfo(
                            c.Hwnd, c.Title, c.ProcessName,
                            IconKey: c.ExePath.ToLowerInvariant(),
                            ExePath: c.ExePath,
                            IconPath: iconPath);
                    })
                    .OrderBy(w => w.Title, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var foregroundKey = WindowInterop.GetForegroundWindowHandle().ToInt64();

                // Применяем результаты на UI-потоке.
                _dispatcherQueue?.TryEnqueue(() =>
                {
                    var diff = WindowCatalogDiff.Diff(_windows, windows);
                    _windows = windows;
                    Interlocked.Exchange(ref _updating, 0);

                    if (diff.Added.Count > 0 || diff.Removed.Count > 0 || diff.Updated.Count > 0)
                    {
                        WindowsChanged?.Invoke(windows);
                    }

                    if (foregroundKey != ForegroundKey)
                    {
                        ForegroundKey = foregroundKey;
                        ForegroundChanged?.Invoke(foregroundKey);
                    }
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WindowMonitor] snapshot failed: {ex.Message}");
                Interlocked.Exchange(ref _updating, 0);
            }
        });
    }

    private static string GetOwnProcessName()
        => Process.GetCurrentProcess().ProcessName;

    public void Dispose()
    {
        _timer?.Stop();
        _timer = null;
    }
}
