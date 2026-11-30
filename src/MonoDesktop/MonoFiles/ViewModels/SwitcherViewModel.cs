using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using MonoDesktop.Core;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>Плитка окна в свитчере.</summary>
public sealed class SwitcherTileItem
{
    /// <summary>Окно Windows (hwnd); null — встроенное приложение Mono.</summary>
    public long? Hwnd { get; }

    /// <summary>Id встроенного приложения Mono; null — обычное окно.</summary>
    public string? AppId { get; }

    public string Title { get; }
    public string Initial { get; }

    /// <summary>Глиф встроенного приложения (для плитки без PNG).</summary>
    public string Glyph { get; } = string.Empty;

    public Microsoft.UI.Xaml.Media.ImageSource? Icon { get; }

    public bool IsMonoApp => AppId is not null;

    /// <summary>Обычное окно Windows.</summary>
    public SwitcherTileItem(WindowInfo window)
    {
        Hwnd = window.Hwnd.ToInt64();
        Title = string.IsNullOrWhiteSpace(window.Title) ? "Без названия" : window.Title;
        Initial = Title.Trim()[..1].ToUpperInvariant();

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

    /// <summary>Встроенное приложение Mono (открывается страницей оболочки).</summary>
    public SwitcherTileItem(MonoAppDefinition app)
    {
        AppId = app.Id;
        Title = app.Name;
        Initial = app.Name.Trim()[..1].ToUpperInvariant();
        Glyph = app.Glyph;
        Icon = null;
    }

    public Microsoft.UI.Xaml.Visibility IconVisibility
        => Icon is null
            ? Microsoft.UI.Xaml.Visibility.Collapsed
            : Microsoft.UI.Xaml.Visibility.Visible;

    /// <summary>Mono Web: фирменный векторный знак вместо глифа (Stage 13.4).</summary>
    public bool IsMonoWeb => string.Equals(
        AppId, MonoDesktop.Core.MonoAppCatalog.BrowserId, StringComparison.OrdinalIgnoreCase);

    public Microsoft.UI.Xaml.Visibility MonoWebVisibility
        => IsMonoWeb
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    public Microsoft.UI.Xaml.Visibility GlyphVisibility
        => Icon is null && IsMonoApp && Glyph.Length > 0 && !IsMonoWeb
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>Монограмма — когда нет ни иконки, ни глифа, ни знака.</summary>
    public Microsoft.UI.Xaml.Visibility FallbackVisibility
        => Icon is null && !(IsMonoApp && Glyph.Length > 0) && !IsMonoWeb
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;
}

/// <summary>
/// ViewModel переключателя окон (Ctrl+Alt+T). Показывает и обычные окна
/// Windows, и открытые встроенные приложения Mono — последние не являются
/// отдельными окнами Win32, поэтому Win32-монитор их не видит (это и была
/// причина пустого переключателя).
/// </summary>
public partial class SwitcherViewModel : ObservableObject
{
    private readonly WindowMonitorService _monitor;
    private readonly WindowActionsService _actions;
    private readonly MonoAppSession _appSession;

    /// <summary>Окно/приложение активировано — UI закрывает свитчер.</summary>
    public event EventHandler<SwitcherTileItem>? WindowActivated;

    public SwitcherViewModel(
        WindowMonitorService monitor,
        WindowActionsService actions,
        MonoAppSession appSession)
    {
        _monitor = monitor;
        _actions = actions;
        _appSession = appSession;
        Windows = new ObservableCollection<SwitcherTileItem>();
    }

    /// <summary>Открытые окна Windows и приложения Mono.</summary>
    [ObservableProperty]
    public partial ObservableCollection<SwitcherTileItem> Windows { get; set; }

    /// <summary>Список пуст (UI показывает пояснение вместо пустого поля).</summary>
    public bool IsEmpty => Windows.Count == 0;

    /// <summary>Видимость пояснения «нет окон» (готовое значение для x:Bind).</summary>
    public Microsoft.UI.Xaml.Visibility EmptyVisibility
        => IsEmpty ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;

    /// <summary>
    /// Обновляет список: сначала открытые приложения Mono (активное первым),
    /// затем окна Windows. Снапшот окон запрашивается немедленно — только что
    /// открытое окно видно сразу, а не через тик монитора.
    /// </summary>
    public void Refresh()
    {
        _monitor.RefreshNow();

        var items = new List<SwitcherTileItem>();

        var openApps = _appSession.OpenApps
            .Select(MonoAppCatalog.Find)
            .Where(app => app is not null)
            .Select(app => app!)
            .OrderByDescending(app => string.Equals(
                app.Id, _appSession.ActiveAppId, StringComparison.OrdinalIgnoreCase));

        items.AddRange(openApps.Select(app => new SwitcherTileItem(app)));
        items.AddRange(_monitor.Windows.Select(w => new SwitcherTileItem(w)));

        Windows = new ObservableCollection<SwitcherTileItem>(items);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyVisibility));
    }

    /// <summary>Активировать окно Windows или открыть приложение Mono.</summary>
    [RelayCommand]
    private void Activate(SwitcherTileItem? tile)
    {
        if (tile is null)
        {
            return;
        }

        if (tile.AppId is { } appId)
        {
            WeakReferenceMessenger.Default
                .Send(new MonoDesktop.Messages.OpenMonoAppMessage(appId));
        }
        else if (tile.Hwnd is { } hwnd)
        {
            _actions.Focus(hwnd);
        }

        WindowActivated?.Invoke(this, tile);
    }
}
