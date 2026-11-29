using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using MonoDesktop.Core;

namespace MonoDesktop.Platform;

/// <summary>
/// Тонкий Win32-слой для управления окнами: перечисление, операции
/// (свернуть/развернуть/восстановить/закрыть/фокус), передний план.
/// Логики решений здесь нет — только вызовы API.
/// </summary>
public static class WindowInterop
{
    // ================== Курсор (автоскрытие Dock, Stage 11.3) ==================

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr hWnd, ref NativePoint point);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hWnd);

    /// <summary>
    /// Позиция курсора относительно клиентской области окна в DIP.
    /// Нужна автоскрытию Dock: XAML-события над WebView2 (отдельное HWND)
    /// не приходят вовсе, а опрос курсора работает всегда. null — курсор
    /// вне окна либо вызов не удался (тогда решение принимает таймер).
    /// </summary>
    public static (double X, double Y)? TryGetCursorPositionInWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero || !GetCursorPos(out var cursor))
        {
            return null;
        }

        // Клиентская область: в оконном режиме заголовок сдвигает начало
        // координат, поэтому переводим экранную точку клиента в экранную.
        var origin = new NativePoint { X = 0, Y = 0 };
        if (!ClientToScreen(hWnd, ref origin))
        {
            return null;
        }

        var dpi = GetDpiForWindow(hWnd);
        var scale = dpi > 0 ? dpi / 96.0 : 1.0;

        var x = (cursor.X - origin.X) / scale;
        var y = (cursor.Y - origin.Y) / scale;

        if (!GetClientRect(hWnd, out var client))
        {
            return (x, y);
        }

        var width = client.Right / scale;
        var height = client.Bottom / scale;

        // Курсор на другой стороне экрана/в другом окне — это не «у кромки».
        if (x < 0 || y < 0 || x > width || y > height)
        {
            return null;
        }

        return (x, y);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);

    // ================== Перечисление ==================

    public static IReadOnlyList<WindowCandidate> GetCandidates(string ownProcessName)
    {
        var result = new List<WindowCandidate>();

        EnumWindows((hWnd, _) =>
        {
            result.Add(GetCandidate(hWnd, ownProcessName));
            return true;
        }, IntPtr.Zero);

        return result;
    }

    public static WindowCandidate GetCandidate(IntPtr hWnd, string ownProcessName)
    {
        var title = GetWindowTitle(hWnd);
        var (processName, exePath) = GetProcessIdentity(hWnd);
        var className = GetClassName(hWnd);
        var visible = IsWindowVisible(hWnd);
        var cloaked = IsCloaked(hWnd);

        const int GWL_EXSTYLE = -20;
        const long WS_EX_TOOLWINDOW = 0x00000080;
        const long WS_EX_APPWINDOW = 0x00040000;
        var exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);

        return new WindowCandidate(
            hWnd,
            title,
            processName,
            className,
            exePath,
            visible,
            cloaked,
            (exStyle & WS_EX_TOOLWINDOW) != 0,
            (exStyle & WS_EX_APPWINDOW) != 0);
    }

    private static string GetWindowTitle(IntPtr hWnd)
    {
        var length = GetWindowTextLength(hWnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(length + 1);
        _ = GetWindowText(hWnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static string GetClassName(IntPtr hWnd)
    {
        var buffer = new StringBuilder(256);
        _ = GetClassName(hWnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static (string Name, string ExePath) GetProcessIdentity(IntPtr hWnd)
    {
        _ = GetWindowThreadProcessId(hWnd, out var processId);

        // Полный путь через QueryFullProcessImageName: нужен для иконок и
        // сопоставления закреплений (достаточно PROCESS_QUERY_LIMITED_INFORMATION).
        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (int)processId);
        if (handle != IntPtr.Zero)
        {
            try
            {
                var buffer = new StringBuilder(1024);
                var size = (uint)buffer.Capacity;
                if (QueryFullProcessImageName(handle, 0, buffer, ref size))
                {
                    var fullPath = buffer.ToString();
                    return (Path.GetFileNameWithoutExtension(fullPath), fullPath);
                }
            }
            finally
            {
                _ = CloseHandle(handle);
            }
        }

        try
        {
            using var process = Process.GetProcessById((int)processId);
            return (process.ProcessName, string.Empty);
        }
        catch
        {
            return (string.Empty, string.Empty);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder exeName, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private static bool IsCloaked(IntPtr hWnd)
    {
        const int DWMWA_CLOAKED = 14;
        var cloaked = 0;
        _ = DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int));
        return cloaked != 0;
    }

    // ================== Операции ==================

    public static void Minimize(IntPtr hWnd)
        => ShowWindowAsync(hWnd, SW_MINIMIZE);

    public static void Restore(IntPtr hWnd)
        => ShowWindowAsync(hWnd, SW_RESTORE);

    public static void Maximize(IntPtr hWnd)
        => ShowWindowAsync(hWnd, SW_MAXIMIZE);

    /// <summary>Закрытие через WM_CLOSE — срабатывают штатные обработки окна.</summary>
    public static void Close(IntPtr hWnd)
        => PostMessage(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

    /// <summary>Передний план: если окно свёрнуто — восстановить, затем активировать.</summary>
    public static void Focus(IntPtr hWnd)
    {
        if (IsIconic(hWnd))
        {
            ShowWindowAsync(hWnd, SW_RESTORE);
        }

        _ = SetForegroundWindow(hWnd);
        _ = BringWindowToTop(hWnd);
    }

    public static IntPtr GetForegroundWindowHandle()
        => GetForegroundWindow();

    public static bool IsMinimized(IntPtr hWnd)
        => IsIconic(hWnd);

    /// <summary>Окно развёрнуто (WS_MAXIMIZE).</summary>
    public static bool IsMaximized(IntPtr hWnd)
    {
        const int GWL_STYLE = -16;
        const long WS_MAXIMIZE = 0x01000000;
        return (GetWindowLong(hWnd, GWL_STYLE) & WS_MAXIMIZE) != 0;
    }

    // ================== Win32 ==================

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern long GetWindowLong(IntPtr hWnd, int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);

    [DllImport("user32.dll")]
    private static extern bool ShowWindowAsync(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr hWnd, uint message, IntPtr wParam, IntPtr lParam);

    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;
    private const int SW_MAXIMIZE = 3;
    private const uint WM_CLOSE = 0x0010;
}
