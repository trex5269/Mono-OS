using CommunityToolkit.Mvvm.ComponentModel;
using MonoDesktop.Models;

namespace MonoDesktop.ViewModels;

/// <summary>ViewModel рабочего стола: состояние и (в будущем) коллекции виджетов и иконок.</summary>
public partial class DesktopViewModel : ObservableObject
{
    /// <summary>Общее состояние приложения.</summary>
    public AppState State { get; } = new();

    /// <summary>Инициализация при создании страницы.</summary>
    public void Initialize() => State.Initialize();
}
