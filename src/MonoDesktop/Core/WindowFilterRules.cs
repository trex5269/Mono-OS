using System;
using System.Collections.Generic;

namespace MonoDesktop.Core;

/// <summary>
/// Чистые правила: какие окна показывать в UI Mono (док, свитчер).
/// Отсекаются: невидимые, без заголовка, cloaked (свёрнутые/приостановленные
/// UWP), tool-окна без AppWindow-флага, системные служебные классы и
/// собственные окна Mono.
/// </summary>
public static class WindowFilterRules
{
    /// <summary>Классы системных служебных поверхностей, которые не «приложения».</summary>
    private static readonly HashSet<string> SkippedClassNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows.UI.Core.CoreWindow",      // Search host, Charms и пр.
        "Shell_TrayWnd",                   // панель задач Windows
        "Progman",                         // рабочий стол Windows
        "WorkerW",
        "SHELLDLL_DefView",
        "SysListView32",
        "XamlExplorerHostIsolatedWindow",
        "ApplicationFrameInputSinkWindow",
        "Shell SecondaryTrayWnd",
    };

    public static bool ShouldShow(WindowCandidate candidate, string ownProcessName)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (!candidate.IsVisible || candidate.IsCloaked)
        {
            return false;
        }

        // Tool-окно скрывается из панелей, если нет явного флага AppWindow.
        if (candidate.IsToolWindow && !candidate.IsAppWindow)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(candidate.Title))
        {
            return false;
        }

        // Собственные окна Mono (основное + «О программе» + служебные).
        if (string.Equals(candidate.ProcessName, ownProcessName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (SkippedClassNames.Contains(candidate.ClassName))
        {
            return false;
        }

        return true;
    }
}
