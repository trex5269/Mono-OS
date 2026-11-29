namespace MonoDesktop.Messages;

/// <summary>Запрос свернуть главное окно оболочки (не приложения!).</summary>
public sealed record WindowMinimizeRequest;

/// <summary>Запрос развернуть/восстановить главное окно оболочки.</summary>
public sealed record WindowToggleMaximizeRequest;

/// <summary>
/// Запрос свернуть встроенное приложение: страница уходит с экрана, но
/// остаётся открытой в сессии — в Dock у неё индикатор «свёрнуто», клик
/// по чипу возвращает её. Окно оболочки НЕ сворачивается.
/// </summary>
public sealed record MinimizeMonoAppMessage(string AppId);

/// <summary>
/// Запрос закрыть встроенное приложение: страница освобождает ресурсы,
/// оболочка возвращается на рабочий стол.
/// </summary>
public sealed record CloseMonoAppMessage(string AppId);
