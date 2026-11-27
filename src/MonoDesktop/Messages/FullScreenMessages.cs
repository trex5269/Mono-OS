namespace MonoDesktop.Messages;

/// <summary>Запрос переключения полноэкранного режима (от панели задач к окну оболочки).</summary>
public sealed record ToggleFullScreenRequest;

/// <summary>Уведомление о смене состояния полноэкранного режима (от окна к панели задач).</summary>
/// <param name="IsFullScreen">true — полноэкранный режим активен.</param>
public sealed record FullScreenChangedMessage(bool IsFullScreen);
