using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>Закреплённое приложение дока (данные из хранилища + готовая иконка).</summary>
public sealed record PinnedItem(string LaunchPath, string Name, string IconPath);

/// <summary>Элемент полосы дока после слияния закреплений и живых окон.</summary>
public sealed record DockItem(
    long? WindowKey,      // hwnd окна; null — закрепление без запущенного окна
    string LaunchPath,    // путь запуска (exe/lnk); для окон — ExePath
    string Name,
    string IconPath,
    bool IsPinned,
    bool IsRunning,
    bool IsActive,        // окно переднего плана
    int WindowCount);     // сколько открытых окон сопоставлено

public static class DockStripBuilder
{
    /// <summary>
    /// Строит полосу дока: сначала закреплённые (в сохранённом порядке),
    /// затем незакреплённые живые окна. Закрепление с запущенным окном
    /// получает флаги IsRunning/IsActive. Встроенные приложения Mono
    /// «запущены», если их страница открыта в оболочке.
    /// </summary>
    public static List<DockItem> Build(
        IReadOnlyList<PinnedItem> pinned,
        IReadOnlyList<WindowInfo> windows,
        long foregroundKey,
        MonoAppSession? appSession = null)
    {
        ArgumentNullException.ThrowIfNull(pinned);
        ArgumentNullException.ThrowIfNull(windows);

        var result = new List<DockItem>();

        // 1. Закрепления (в сохранённом порядке) + сопоставленные окна.
        var unpinnedWindows = new List<WindowInfo>(windows);

        foreach (var pin in pinned)
        {
            // Встроенное приложение Mono: не окно Win32, состояние — из сессии.
            if (MonoAppCatalog.Find(pin.LaunchPath) is { } monoApp)
            {
                var isOpen = appSession?.IsOpen(monoApp.Id) == true;
                var isMonoActive = isOpen && string.Equals(
                    appSession?.ActiveAppId, monoApp.Id, StringComparison.OrdinalIgnoreCase);

                result.Add(new DockItem(
                    WindowKey: null,
                    LaunchPath: pin.LaunchPath,
                    // Имя ВСТРОЕННОГО приложения берётся из каталога, а не из
                    // хранилища: иначе старые закрепления навсегда сохраняли
                    // прежнее название (Stage 13.4: «Браузер» → «Mono Web»).
                    Name: monoApp.Name,
                    IconPath: pin.IconPath,
                    IsPinned: true,
                    IsRunning: isOpen,
                    IsActive: isMonoActive,
                    WindowCount: isOpen ? 1 : 0));

                continue;
            }

            var matched = windows
                .Where(w => MatchesRunning(pin.LaunchPath, w.ExePath, w.ProcessName))
                .ToList();

            foreach (var w in matched)
            {
                unpinnedWindows.Remove(w);
            }

            var isActive = matched.Any(w => w.Hwnd.ToInt64() == foregroundKey);

            result.Add(new DockItem(
                WindowKey: matched.Count > 0 ? matched[0].Hwnd.ToInt64() : null,
                LaunchPath: pin.LaunchPath,
                Name: pin.Name,
                IconPath: pin.IconPath,
                IsPinned: true,
                IsRunning: matched.Count > 0,
                IsActive: isActive,
                WindowCount: matched.Count));
        }

        // 2. Открытые встроенные приложения Mono, которых нет среди закреплений
        //    (Stage 11.2). Без этого свёрнутое приложение пропадало бы из дока
        //    и вернуть его было бы нечем: Win32-монитор такие страницы не видит.
        if (appSession is not null)
        {
            foreach (var appId in appSession.OpenApps)
            {
                if (pinned.Any(p => string.Equals(
                        MonoAppCatalog.Find(p.LaunchPath)?.Id, appId,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var app = MonoAppCatalog.Find(appId);
                if (app is null)
                {
                    continue;
                }

                result.Add(new DockItem(
                    WindowKey: null,
                    LaunchPath: app.Id,
                    Name: app.Name,
                    IconPath: string.Empty,
                    IsPinned: false,
                    IsRunning: true,
                    IsActive: string.Equals(
                        appSession.ActiveAppId, app.Id, StringComparison.OrdinalIgnoreCase),
                    WindowCount: 1));
            }
        }

        // 3. Незакреплённые живые окна.
        foreach (var window in unpinnedWindows)
        {
            result.Add(new DockItem(
                WindowKey: window.Hwnd.ToInt64(),
                LaunchPath: window.ExePath,
                Name: window.Title,
                IconPath: window.IconPath,
                IsPinned: false,
                IsRunning: true,
                IsActive: window.Hwnd.ToInt64() == foregroundKey,
                WindowCount: 1));
        }

        return result;
    }

    /// <summary>
    /// Сопоставление живого окна с закреплением: по нормализованному пути exe
    /// либо по имени процесса (покрывает .lnk-закрепления).
    /// </summary>
    public static bool MatchesRunning(string launchPath, string windowExePath, string windowProcessName)
    {
        // Встроенные приложения Mono живут внутри оболочки, а не отдельным
        // процессом: не сопоставляем их с чужими окнами по имени процесса.
        if (MonoAppCatalog.IsMonoApp(launchPath))
        {
            return false;
        }

        var normalizedLaunch = PinnedAppsStore.NormalizeKey(launchPath);

        if (!string.IsNullOrWhiteSpace(windowExePath)
            && PinnedAppsStore.NormalizeKey(windowExePath) == normalizedLaunch)
        {
            return true;
        }

        var launchFileName = Path.GetFileNameWithoutExtension(launchPath);
        return !string.IsNullOrWhiteSpace(launchFileName)
               && string.Equals(launchFileName, windowProcessName, StringComparison.OrdinalIgnoreCase);
    }
}
