using System;

namespace MonoDesktop.Core;

/// <summary>Сырые данные кандидата окна, собранные интеропом (EnumWindows).
/// Чистые данные без WinUI-типов — для правил фильтрации.</summary>
public sealed record WindowCandidate(
    nint Hwnd,
    string Title,
    string ProcessName,
    string ClassName,
    string ExePath,
    bool IsVisible,
    bool IsCloaked,
    bool IsToolWindow,
    bool IsAppWindow);

/// <summary>Отфильтрованное окно для UI Mono (док, свитчер).</summary>
public sealed record WindowInfo(
    nint Hwnd,
    string Title,
    string ProcessName,
    string IconKey,
    string ExePath,
    string IconPath)
{
    /// <summary>Ключ для дифа и связывания — уникален на окно.</summary>
    public long Key => Hwnd.ToInt64();
}
