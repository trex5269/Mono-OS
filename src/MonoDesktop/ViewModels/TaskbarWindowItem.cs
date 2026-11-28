using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace MonoDesktop.ViewModels;

/// <summary>Кнопка окна в доке: состояние активности переключает оформление.</summary>
public partial class TaskbarWindowItem : ObservableObject
{
    public nint Hwnd { get; }

    public string Title { get; }

    /// <summary>Первая буква заголовка (моно-чип; иконки приложений — в 6.2).</summary>
    public string Initial { get; }

    public TaskbarWindowItem(nint hwnd, string title)
    {
        Hwnd = hwnd;
        Title = title;
        Initial = string.IsNullOrWhiteSpace(title) ? "?" : title.Trim()[..1].ToUpperInvariant();
    }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    /// <summary>Индикатор активного окна (полоска под чипом).</summary>
    public Microsoft.UI.Xaml.Visibility IndicatorVisibility
        => IsActive ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    partial void OnIsActiveChanged(bool value)
        => OnPropertyChanged(nameof(IndicatorVisibility));
}
