namespace MonoDesktop.Messages;

/// <summary>
/// Запрос открыть встроенное приложение Mono (Stage 9.2). Оболочка
/// сопоставляет Id со страницей и навигирует; неизвестный Id игнорируется.
/// </summary>
public sealed record OpenMonoAppMessage(string AppId);
