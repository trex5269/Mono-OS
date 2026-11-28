using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace MonoDesktop.Platform;

/// <summary>
/// Глобальная регистрация горячих клавиш через RegisterHotKey на
/// message-only окне (безопасный механизм: не хук клавиатуры).
///
/// ВАЖНО: Alt+Tab зарезервирован системой Windows (RegisterHotKey
/// возвращает error 1409 ERROR_HOTKEY_ALREADY_REGISTERED даже без Mono —
/// проверено диагностикой), поэтому свитчер вешается на Ctrl+Alt+T.
/// Если комбинация занята другим приложением — регистрация вернёт null,
/// UI должен иметь fallback-вход (кнопки/меню).
/// </summary>
public sealed class HotkeyRegistration : IDisposable
{
    public const uint MOD_ALT = 0x0001;
    public const uint MOD_CONTROL = 0x0002;
    public const uint MOD_SHIFT = 0x0004;
    public const uint MOD_NOREPEAT = 0x4000;

    public const int IdSwitchWindows = 1;

    private readonly IntPtr _hwnd;
    private readonly List<int> _registeredIds = new();

    private HotkeyRegistration(IntPtr hwnd) => _hwnd = hwnd;

    /// <summary>Горячая клавиша нажата (поток message-окна; маршалинг — на получателе).</summary>
    public event Action<int>? HotkeyPressed;

    /// <summary>
    /// Регистрирует Ctrl+Alt+T → свитчер окон (Alt+Tab зарезервирован Windows).
    /// Возвращает registration или null (комбинация занята) — UI должен иметь
    /// fallback-вход.
    /// </summary>
    public static HotkeyRegistration? TryRegisterSwitcherHotkey()
    {
        var window = MessageWindow.GetOrCreate();

        if (!NativeMethods.RegisterHotKey(
                window.Handle, IdSwitchWindows,
                MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, NativeMethods.VK_T))
        {
            var error = Marshal.GetLastWin32Error();
            System.Diagnostics.Debug.WriteLine(
                $"[Hotkey] Ctrl+Alt+T register failed (error {error}) — fallback mode.");
            return null;
        }

        var registration = new HotkeyRegistration(window.Handle);
        registration._registeredIds.Add(IdSwitchWindows);
        window.MessageReceived += registration.OnMessage;
        return registration;
    }

    private void OnMessage(uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == 0x0312 && unchecked((int)(long)wParam) == IdSwitchWindows)
        {
            HotkeyPressed?.Invoke(IdSwitchWindows);
        }
    }

    public void Dispose()
    {
        foreach (var id in _registeredIds)
        {
            _ = NativeMethods.UnregisterHotKey(_hwnd, id);
        }

        _registeredIds.Clear();
    }

    private static class NativeMethods
    {
        public const uint VK_T = 0x54;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(
            IntPtr hWnd, int id, uint modifiers, uint virtualKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
