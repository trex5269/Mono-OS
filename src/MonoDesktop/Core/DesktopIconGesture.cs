using System;

namespace MonoDesktop.Core;

/// <summary>Что означает отпускание кнопки мыши на ярлыке.</summary>
public enum DesktopGestureOutcome
{
    /// <summary>Нажатие вне ярлыка — ничего не делаем.</summary>
    None,

    /// <summary>Короткое нажатие без движения — запуск приложения.</summary>
    Launch,

    /// <summary>Указатель сместился дальше порога — перемещение ярлыка.</summary>
    Move,
}

/// <summary>
/// Жест «нажал — сдвинул — отпустил» на ярлыке рабочего стола (Stage 11.1).
///
/// Чистая логика без WinUI: определяет, чем закончилось взаимодействие —
/// запуском приложения (клик) или перемещением (drag). Порог отделяет
/// случайное дрожание мыши от настоящего перетаскивания, поэтому клик
/// никогда не превращается в перенос и наоборот.
///
/// Разделение нужно потому, что запуск возможен по ОДИНОЧНОМУ нажатию:
/// раньше он был привязан к DoubleTapped, который ломался захватом указателя.
/// </summary>
public sealed class DesktopIconGesture
{
    private string? _iconId;
    private double _startX;
    private double _startY;
    private bool _isDragging;

    /// <summary>Id ярлыка, на котором началось нажатие; null — нажатие вне ярлыка.</summary>
    public string? IconId => _iconId;

    /// <summary>Пользователь уже сдвинул ярлык дальше порога.</summary>
    public bool IsDragging => _isDragging;

    /// <summary>Начало нажатия. <paramref name="iconId"/> null — мимо ярлыка.</summary>
    public void Press(string? iconId, double x, double y)
    {
        _iconId = iconId;
        _startX = x;
        _startY = y;
        _isDragging = false;
    }

    /// <summary>
    /// Движение указателя. Переход в режим перемещения происходит один раз —
    /// когда смещение от точки нажатия превысило порог.
    /// </summary>
    public void MoveTo(double x, double y)
    {
        if (_iconId is null || _isDragging)
        {
            return;
        }

        if (DesktopShortcutLayout.ExceedsDragThreshold(x - _startX, y - _startY))
        {
            _isDragging = true;
        }
    }

    /// <summary>
    /// Отпускание: возвращает итог жеста и сбрасывает состояние.
    /// Вызывающий сам решает, что делать (запуск/перенос/ничего).
    /// </summary>
    public DesktopGestureOutcome Release()
    {
        var outcome = _iconId is null
            ? DesktopGestureOutcome.None
            : _isDragging
                ? DesktopGestureOutcome.Move
                : DesktopGestureOutcome.Launch;

        _iconId = null;
        _isDragging = false;
        return outcome;
    }

    /// <summary>Сброс без действия (например, потерян захват указателя).</summary>
    public void Cancel()
    {
        _iconId = null;
        _isDragging = false;
    }
}
