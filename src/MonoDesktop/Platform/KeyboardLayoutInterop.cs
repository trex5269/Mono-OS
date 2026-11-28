using System;
using System.Runtime.InteropServices;

namespace MonoDesktop.Platform;

/// <summary>
/// Раскладка клавиатуры активного окна (как в системном трее Windows):
/// GetKeyboardLayout потока окна переднего плана.
/// </summary>
public static class KeyboardLayoutInterop
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint idThread);

    /// <summary>HKL раскладки окна переднего плана (0 — не удалось определить).</summary>
    public static uint GetForegroundLayout()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return 0;
        }

        var threadId = GetWindowThreadProcessId(hwnd, IntPtr.Zero);
        if (threadId == 0)
        {
            return 0;
        }

        return unchecked((uint)GetKeyboardLayout(threadId).ToInt64());
    }
}
