using System;
using MonoDesktop.Platform;

namespace MonoDesktop.Services;

/// <summary>Операции над окнами (свернуть/развернуть/восстановить/закрыть/фокус).</summary>
public sealed class WindowActionsService
{
    public void Minimize(long hwnd) => WindowInterop.Minimize(ToHandle(hwnd));

    public void Maximize(long hwnd) => WindowInterop.Maximize(ToHandle(hwnd));

    public void Restore(long hwnd) => WindowInterop.Restore(ToHandle(hwnd));

    public void Close(long hwnd) => WindowInterop.Close(ToHandle(hwnd));

    public void Focus(long hwnd) => WindowInterop.Focus(ToHandle(hwnd));

    /// <summary>Окно в фокусе → свернуть; иначе → вывести на передний план.</summary>
    public void FocusOrMinimize(long hwnd, long foregroundKey)
    {
        if (hwnd == foregroundKey)
        {
            Minimize(hwnd);
        }
        else
        {
            Focus(hwnd);
        }
    }

    private static IntPtr ToHandle(long hwnd)
        => new IntPtr(hwnd);
}
