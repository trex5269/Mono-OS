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
    public SwitcherTileItem(WindowInfo window)
    {
        Hwnd = window.Hwnd.ToInt64();
        Title = window.Title;
        Initial = string.IsNullOrWhiteSpace(window.Title)
            ? "?"
            : window.Title.Trim()[..1].ToUpperInvariant();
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
