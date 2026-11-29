namespace MonoDesktop.Messages;

/// <summary>Запрос свернуть главное окно оболочки (кнопка «Свернуть» в шапке приложения).</summary>
public sealed record WindowMinimizeRequest;

/// <summary>Запрос развернуть/восстановить главное окно оболочки.</summary>
public sealed record WindowToggleMaximizeRequest;

/// <summary>
/// Запрос закрыть встроенное приложение: страница освобождает ресурсы,
/// оболочка возвращается на рабочий стол.
/// </summary>
public sealed record CloseMonoAppMessage(string AppId);
