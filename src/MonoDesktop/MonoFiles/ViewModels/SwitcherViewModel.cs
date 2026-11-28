using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>Плитка окна в свитчере.</summary>
public sealed class SwitcherTileItem
{
    public Microsoft.UI.Xaml.Media.ImageSource? Icon { get; }

    public Microsoft.UI.Xaml.Visibility IconVisibility
        => Icon is null ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    public Microsoft.UI.Xaml.Visibility FallbackVisibility
        => Icon is null ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    public SwitcherTileItem(WindowInfo window)
    {
        Hwnd = window.Hwnd.ToInt64();
        Title = window.Title;
        Initial = string.IsNullOrWhiteSpace(window.Title)
            ? "?"
            : window.Title.Trim()[..1].ToUpperInvariant();

        try
        {
            Icon = string.IsNullOrEmpty(window.IconPath) || !System.IO.File.Exists(window.IconPath)
                ? null
                : new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(window.IconPath));
        }
        catch
        {
            Icon = null;
        }
    }

    public long Hwnd { get; }
    public string Title { get; }
    public string Initial { get; }
}

/// <summary>ViewModel переключателя окон (Alt+Tab в стиле Mono).</summary>
public partial class SwitcherViewModel : ObservableObject
{
    private readonly WindowMonitorService _monitor;
    private readonly WindowActionsService _actions;

    /// <summary>Окно активировано — UI закрывает свитчер.</summary>
    public event EventHandler<SwitcherTileItem>? WindowActivated;

    public SwitcherViewModel(WindowMonitorService monitor, WindowActionsService actions)
    {
        _monitor = monitor;
        _actions = actions;
        Windows = new ObservableCollection<SwitcherTileItem>();
    }

    /// <summary>Открытые окна (живой снапшот монитора).</summary>
    [ObservableProperty]
    public partial ObservableCollection<SwitcherTileItem> Windows { get; set; }

    /// <summary>Обновляет список из монитора (перед показом свитчера).</summary>
    public void Refresh()
    {
        var items = _monitor.Windows
            .Select(w => new SwitcherTileItem(w))
            .ToList();

        Windows = new ObservableCollection<SwitcherTileItem>(items);
    }

    /// <summary>Активировать окно.</summary>
    [RelayCommand]
    private void Activate(SwitcherTileItem? tile)
    {
        if (tile is null)
        {
            return;
        }

        _actions.Focus(tile.Hwnd);
        WindowActivated?.Invoke(this, tile);
    }
}
