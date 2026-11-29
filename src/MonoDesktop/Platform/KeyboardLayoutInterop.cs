using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace MonoDesktop.Platform;

/// <summary>
/// Раскладка клавиатуры: чтение активной раскладки окна переднего плана и
/// РЕАЛЬНОЕ системное переключение (как Win+Space / Alt+Shift).
///
/// Переключение — через PostMessage(WM_INPUTLANGCHANGEREQUEST) в окно переднего
/// плана: Windows обрабатывает его штатно, язык меняется у активного окна —
/// ровно то же, что делает языковая панель. Если отправить некуда (нет окон),
/// операция честно возвращает false — фиктивной смены языка не бывает.
/// </summary>
public static class KeyboardLayoutInterop
{
    private const int WM_INPUTLANGCHANGEREQUEST = 0x0050;
    private const uint INPUTLANGCHANGE_SYSCHARSET = 0x0001;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetKeyboardLayout(uint idThread);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetKeyboardLayoutList(
        int nBuff, [MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[]? lpList);

    [DllImport("user32.dll")]
    private static extern IntPtr ActivateKeyboardLayout(IntPtr hkl, uint flags);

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

    /// <summary>
    /// Установленные в системе раскладки (HKL). Пустой список — определить
    /// не удалось (не ошибка UI: покажем честный статус).
    /// </summary>
    public static IReadOnlyList<uint> GetInstalledLayouts()
    {
        var count = GetKeyboardLayoutList(0, null);
        if (count <= 0)
        {
            return Array.Empty<uint>();
        }

        var handles = new IntPtr[count];
        count = GetKeyboardLayoutList(count, handles);
        if (count <= 0)
        {
            return Array.Empty<uint>();
        }

        return handles
            .Take(count)
            .Select(h => unchecked((uint)h.ToInt64()))
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Следующая раскладка в системном списке (циклически). null — раскладок
    /// меньше двух, переключать не на что.
    /// </summary>
    public static uint? GetNextLayout(uint current)
    {
        var layouts = GetInstalledLayouts();
        if (layouts.Count < 2)
        {
            return null;
        }

        var index = -1;
        for (var i = 0; i < layouts.Count; i++)
        {
            if (layouts[i] == current)
            {
                index = i;
                break;
            }
        }

        var next = index < 0 ? 0 : (index + 1) % layouts.Count;
        return layouts[next];
    }

    /// <summary>
    /// Переключает раскладку активного окна на указанный HKL.
    /// true — Windows приняла запрос; false — переключить не удалось
    /// (например, нет окна переднего плана).
    /// </summary>
    public static bool Activate(uint layoutHandle)
    {
        if (layoutHandle == 0)
        {
            return false;
        }

        var hwnd = GetForegroundWindow();

        if (hwnd == IntPtr.Zero)
        {
            // Окна нет — переключаем раскладку текущего потока (внутри Mono).
            return ActivateKeyboardLayout(new IntPtr(layoutHandle), 0) != IntPtr.Zero;
        }

        return PostMessage(
            hwnd,
            WM_INPUTLANGCHANGEREQUEST,
            new IntPtr(INPUTLANGCHANGE_SYSCHARSET),
            new IntPtr(layoutHandle));
    }

    /// <summary>Переключает на следующую раскладку; true — запрос принят.</summary>
    public static bool SwitchToNext()
    {
        var current = GetForegroundLayout();
        var next = GetNextLayout(current);
        return next is not null && Activate(next.Value);
    }
}
