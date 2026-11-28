using System;
using System.Runtime.InteropServices;

namespace MonoDesktop.Platform;

/// <summary>
/// Скрытое message-only окно Win32 для приёма системных сообщений
/// (WM_HOTKEY от RegisterHotKey). Один экземпляр на процесс.
/// </summary>
public sealed class MessageWindow : IDisposable
{
    private const string ClassName = "MonoMessageWindow";
    private const uint WM_HOTKEY = 0x0312;
    private const int HWND_MESSAGE = -3;

    private static MessageWindow? _instance;
    private static IntPtr _hwnd;
    private static NativeMethods.WndProcDelegate? _wndProcDelegate;
    private static bool _classRegistered;

    /// <summary>Сообщение received (в потоке окна; маршалинг — на получателе).</summary>
    public event Action<uint, IntPtr, IntPtr>? MessageReceived;

    private MessageWindow(IntPtr hwnd) => _hwnd = hwnd;

    /// <summary>Создаёт (или возвращает существующее) message-only окно.</summary>
    public static MessageWindow GetOrCreate()
    {
        if (_instance is not null && _hwnd != IntPtr.Zero)
        {
            return _instance;
        }

        EnsureClassRegistered();

        _wndProcDelegate = WndProc;
        _hwnd = NativeMethods.CreateWindowEx(
            0, ClassName, ClassName, 0, 0, 0, 0, 0,
            NativeMethods.HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"Не удалось создать message-only окно (error {Marshal.GetLastWin32Error()}).");
        }

        _instance = new MessageWindow(_hwnd);
        return _instance;
    }

    public IntPtr Handle => _hwnd;

    private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_HOTKEY && _instance is not null)
        {
            _instance.MessageReceived?.Invoke(msg, wParam, lParam);
        }

        return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private static void EnsureClassRegistered()
    {
        if (_classRegistered)
        {
            return;
        }

        var wc = new NativeMethods.WNDCLASSEXW
        {
            cbSize = (uint)Marshal.SizeOf<NativeMethods.WNDCLASSEXW>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate = WndProc),
            lpszClassName = ClassName,
            hInstance = NativeMethods.GetModuleHandleW(null),
        };

        var atom = NativeMethods.RegisterClassExW(ref wc);
        if (atom == 0)
        {
            var error = Marshal.GetLastWin32Error();
            if (error != 1410) // ERROR_CLASS_ALREADY_EXISTS
            {
                throw new InvalidOperationException(
                    $"RegisterClassExW failed (error {error}).");
            }
        }

        _classRegistered = true;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            _ = NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
            _instance = null;
        }
    }

    private static class NativeMethods
    {
        public static IntPtr HWND_MESSAGE = new(-3);

        public delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WNDCLASSEXW
        {
            public uint cbSize;
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string? lpszMenuName;
            [MarshalAs(UnmanagedType.LPWStr)]
            public string lpszClassName;
            public IntPtr hIconSm;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern ushort RegisterClassExW(ref WNDCLASSEXW wc);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateWindowEx(
            uint styleEx, string className, string windowName, uint style,
            int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll")]
        public static extern bool DestroyWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr GetModuleHandleW(string? moduleName);
    }
}
