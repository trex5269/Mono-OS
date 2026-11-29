using System;

namespace MonoDesktop.Core;

/// <summary>Почему Dock виден/скрыт в текущий момент (для анимации и отладки).</summary>
public enum DockRevealReason
{
    /// <summary>Автоскрытие выключено настройкой — Dock виден всегда.</summary>
    AlwaysVisible,

    /// <summary>Открыт рабочий стол — Dock виден всегда.</summary>
    Desktop,

    /// <summary>Курсор у нижней кромки — Dock показан поверх приложения.</summary>
    Hover,

    /// <summary>Открыт лаунчер/свитчер/быстрые настройки — Dock нужен.</summary>
    Overlay,

    /// <summary>Приложение открыто, курсор не у кромки — Dock скрыт.</summary>
    Hidden,
}

/// <summary>
/// Логика видимости Dock (Stage 11.3): должна ли панель быть на экране.
///
/// Чистая, без WinUI — поэтому полностью тестируемая. Оболочка передаёт
/// сюда факты (настройка, открытая поверхность, наведение на кромку), а
/// <see cref="Visibility"/> возвращает решение.
///
/// Правила:
///  · автоскрытие выключено → Dock виден всегда;
///  · открыт рабочий стол → Dock виден всегда (там нет «приложения»);
///  · открыто приложение/Файлы/Настройки → Dock скрыт, но показывается при
///    наведении на нижнюю кромку или пока открыт оверлей;
///  · уход курсора → скрытие с задержкой (антимигание на границе).
///
/// Время передаётся снаружи (<see cref="Tick"/>): внутри нет часов, поэтому
/// поведение детерминировано и проверяется тестами без ожиданий.
/// </summary>
public sealed class DockVisibilityState
{
    /// <summary>Задержка перед скрытием после ухода курсора (мс).</summary>
    public const int HideDelayMs = 350;

    private bool _autoHide = true;
    private bool _appOpen;
    private bool _pointerAtEdge;
    private bool _overlayOpen;

    /// <summary>Идёт отсчёт до скрытия (курсор уже ушёл с кромки).</summary>
    private bool _pendingHide;

    /// <summary>Момент, после которого Dock можно прятать; null — ещё не назначен.</summary>
    private DateTime? _hideAt;

    /// <summary>Автоскрытие включено (настройка пользователя).</summary>
    public bool AutoHide
    {
        get => _autoHide;
        set
        {
            if (_autoHide == value)
            {
                return;
            }

            _autoHide = value;
            CancelPendingHide();
            Recalculate();
        }
    }

    /// <summary>Открыта поверхность приложения (страница, отличная от рабочего стола).</summary>
    public bool AppOpen
    {
        get => _appOpen;
        set
        {
            if (_appOpen == value)
            {
                return;
            }

            _appOpen = value;
            if (!value)
            {
                CancelPendingHide();
            }

            Recalculate();
        }
    }

    /// <summary>Курсор в зоне показа у нижней кромки.</summary>
    public bool PointerAtEdge
    {
        get => _pointerAtEdge;
        set
        {
            if (_pointerAtEdge == value)
            {
                return;
            }

            _pointerAtEdge = value;

            if (value)
            {
                // Курсор вернулся — отменяем скрытие, Dock остаётся видимым.
                CancelPendingHide();
            }
            else if (_autoHide && _appOpen && !_overlayOpen)
            {
                // Курсор ушёл — Dock пока НЕ прячем: ждём задержку в Tick,
                // иначе панель мигала бы на каждом пересечении границы.
                _pendingHide = true;
                _hideAt = null;
            }

            Recalculate();
        }
    }

    /// <summary>Открыт оверлей, которому нужен Dock (лаунчер/свитчер/настройки).</summary>
    public bool OverlayOpen
    {
        get => _overlayOpen;
        set
        {
            if (_overlayOpen == value)
            {
                return;
            }

            _overlayOpen = value;
            if (value)
            {
                CancelPendingHide();
            }

            Recalculate();
        }
    }

    /// <summary>Текущее решение: почему Dock виден или скрыт.</summary>
    public DockRevealReason Reason { get; private set; } = DockRevealReason.Desktop;

    /// <summary>Dock должен быть виден.</summary>
    public bool Visibility => Reason != DockRevealReason.Hidden;

    /// <summary>Стоит ли резервировать место под Dock (а не показывать поверх).</summary>
    public bool ReservesLayoutSpace
        => Reason is DockRevealReason.AlwaysVisible or DockRevealReason.Desktop;

    /// <summary>Изменилось решение о видимости (для запуска анимации).</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Изменилась ПРИЧИНА (в том числе без смены видимости): например,
    /// рабочий стол → наведение на кромку. Нужен для пересчёта отступа
    /// рабочей области, который зависит от <see cref="ReservesLayoutSpace"/>.
    /// </summary>
    public event EventHandler? ReasonChanged;

    /// <summary>
    /// Тик таймера. Если курсор ушёл с кромки и задержка истекла — Dock
    /// прячется. Возвращает true, если решение изменилось.
    /// </summary>
    public bool Tick(DateTime now)
    {
        if (!_pendingHide)
        {
            return false;
        }

        if (!_autoHide || !_appOpen || _pointerAtEdge || _overlayOpen)
        {
            CancelPendingHide();
            return false;
        }

        if (_hideAt is null)
        {
            // Первый тик после ухода курсора — назначаем безопасный момент.
            _hideAt = now.AddMilliseconds(HideDelayMs);
            return false;
        }

        if (now < _hideAt.Value)
        {
            return false;
        }

        CancelPendingHide();
        return Recalculate();
    }

    /// <summary>Пересчитать решение (например, после смены настройки).</summary>
    public bool Refresh() => Recalculate();

    private void CancelPendingHide()
    {
        _pendingHide = false;
        _hideAt = null;
    }

    private bool Recalculate()
    {
        var reason = Calculate();

        if (reason == Reason)
        {
            return false;
        }

        var wasVisible = Visibility;
        Reason = reason;

        // Сначала причина (нужен пересчёт отступа), затем видимость.
        ReasonChanged?.Invoke(this, EventArgs.Empty);

        if (wasVisible != Visibility)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return wasVisible != Visibility;
    }

    private DockRevealReason Calculate()
    {
        if (!_autoHide)
        {
            return DockRevealReason.AlwaysVisible;
        }

        if (!_appOpen)
        {
            return DockRevealReason.Desktop;
        }

        if (_overlayOpen)
        {
            return DockRevealReason.Overlay;
        }

        if (_pointerAtEdge)
        {
            return DockRevealReason.Hover;
        }

        // Курсор ушёл, но задержка ещё не вышла — Dock остаётся видимым.
        return _pendingHide ? DockRevealReason.Hover : DockRevealReason.Hidden;
    }
}

/// <summary>
/// Геометрия зоны показа Dock (Stage 11.3). Отдельная чистая функция:
/// UI-слой опрашивает позицию курсора и спрашивает, у кромки ли он.
///
/// Зона расширяется до высоты самой панели, когда она видна: иначе Dock
/// прятался бы из-под курсора, стоящего на его кнопках. Когда панель скрыта,
/// зона — тонкая полоска у нижней кромки, чтобы Dock не выезжал от любого
/// движения мыши внизу рабочей области.
/// </summary>
public static class DockHitTesting
{
    /// <summary>Толщина зоны показа у скрытого Dock (DIP).</summary>
    public const double HiddenRevealBand = 6;

    /// <param name="yDip">Координата курсора по вертикали (DIP, от верха окна).</param>
    /// <param name="viewportHeight">Высота рабочей области (DIP).</param>
    /// <param name="taskbarHeight">Фактическая высота панели (DIP).</param>
    /// <param name="dockVisible">Панель сейчас на экране.</param>
    public static bool IsInRevealBand(
        double yDip, double viewportHeight, double taskbarHeight, bool dockVisible)
    {
        if (viewportHeight <= 0)
        {
            return false;
        }

        var band = dockVisible
            ? Math.Max(taskbarHeight, HiddenRevealBand)
            : HiddenRevealBand;

        // Небольшой запас вниз: курсор у самого края (или за ним, при
        // захвате) всё ещё считается наведённым на кромку.
        return yDip >= viewportHeight - band;
    }
}
