using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using MonoDesktop.Core;
using MonoDesktop.Models;
using MonoDesktop.MonoFiles.Services;
using MonoDesktop.MonoFiles.ViewModels;
using MonoDesktop.Services;

namespace MonoDesktop.ViewModels;

/// <summary>Плитка ярлыка рабочего стола с готовыми ImageSource/Visibility для x:Bind.</summary>
public sealed partial class DesktopIconItem : ObservableObject
{
    private int _column;
    private int _row;

    public DesktopShortcutDto Shortcut { get; }

    public DesktopIconItem(DesktopShortcutDto shortcut)
    {
        Shortcut = shortcut;
        _column = shortcut.Column;
        _row = shortcut.Row;
        Icon = LoadIcon(shortcut);
    }

    public string Id => Shortcut.Id;
    public string Name => Shortcut.Name;

    /// <summary>Текущая колонка (меняется во время перетаскивания).</summary>
    public int Column
    {
        get => _column;
        private set
        {
            if (SetProperty(ref _column, value))
            {
                OnPropertyChanged(nameof(IconLeft));
            }
        }
    }

    /// <summary>Текущая строка (меняется во время перетаскивания).</summary>
    public int Row
    {
        get => _row;
        private set
        {
            if (SetProperty(ref _row, value))
            {
                OnPropertyChanged(nameof(IconTop));
            }
        }
    }

    /// <summary>Пиксельная позиция в Canvas (ячейка 104×100 + отступ 12).</summary>
    public double IconLeft => 12 + Column * 104.0;
    public double IconTop => 12 + Row * 100.0;

    /// <summary>Иконка приложения (PNG из кэша); null — fallback.</summary>
    public ImageSource? Icon { get; }

    public string Initial => string.IsNullOrWhiteSpace(Name)
        ? "?" : Name.Trim()[..1].ToUpperInvariant();

    /// <summary>Глиф встроенного приложения Mono (пусто — нет).</summary>
    public string Glyph
        => MonoAppCatalog.Find(Shortcut.Target)?.Glyph ?? string.Empty;

    public bool HasGlyph => Glyph.Length > 0;

    /// <summary>Mono Web: фирменный векторный знак вместо глифа (Stage 13.4).</summary>
    public bool IsMonoWeb => string.Equals(
        MonoAppCatalog.Find(Shortcut.Target)?.Id,
        MonoAppCatalog.BrowserId,
        StringComparison.OrdinalIgnoreCase);

    public Visibility MonoWebVisibility
        => IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    public Visibility IconVisibility
        => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Глиф вместо монограммы (встроенные приложения Mono).</summary>
    public Visibility GlyphVisibility
        => Icon is null && HasGlyph && !IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FallbackVisibility
        => Icon is null && !HasGlyph && !IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    private static ImageSource? LoadIcon(DesktopShortcutDto shortcut)
    {
        try
        {
            if (string.IsNullOrEmpty(shortcut.IconKey) || !File.Exists(shortcut.IconKey))
            {
                return null;
            }

            return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(shortcut.IconKey));
        }
        catch (Exception)
        {
            return null;
        }
    }
}

/// <summary>
/// ViewModel рабочего стола (Stage 9.1): ярлыки, запуск двойным кликом,
/// перемещение, закрепление из лаунчера, удаление ярлыка (не приложения).
/// Раскладка и хранение — в Core (тестируемо).
/// </summary>
public partial class DesktopViewModel : ObservableObject
{
    private readonly AppLibraryService _library;
    private readonly AppLibraryViewModel _launcher;

    private static string StorePath => MonoDataPaths.Default.DesktopShortcutsFile;

    public DesktopViewModel(AppLibraryService library, AppLibraryViewModel launcher)
    {
        _library = library;
        _launcher = launcher;
        State.Initialize();
        Reload();
    }

    /// <summary>Общее состояние приложения.</summary>
    public AppState State { get; } = new();

    /// <summary>Ярлыки рабочего стола.</summary>
    public ObservableCollection<DesktopIconItem> Icons { get; } = new();

    /// <summary>Сообщение состояния (ошибки запуска).</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Число строк сетки (обновляется из UI при изменении размера).</summary>
    public int GridRows { get; set; } = 6;

    /// <summary>
    /// Число ВИДИМЫХ колонок сетки — из фактической ширины зоны ярлыков.
    /// Ограничение перемещения и нормализации идёт по нему, а не по
    /// техническому максимуму (Stage 12.2): иначе ярлык можно было бросить
    /// в невидимую колонку и потерять.
    /// </summary>
    public int GridColumns { get; set; } = DesktopShortcutLayout.DefaultColumns;

    public void Initialize() => Reload();

    /// <summary>Перечитывает ярлыки из хранилища и нормализует раскладку.</summary>
    public void Reload()
    {
        try
        {
            var normalized = DesktopShortcutLayout.Normalize(
                DesktopShortcutsStore.Load(StorePath), GridRows, GridColumns);

            Icons.Clear();
            foreach (var shortcut in normalized)
            {
                Icons.Add(new DesktopIconItem(shortcut));
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Ярлыки: {ex.Message}";
        }
    }

    /// <summary>Запуск ярлыка (двойной клик / Enter / меню «Открыть»).</summary>
    public async System.Threading.Tasks.Task LaunchAsync(DesktopIconItem? icon)
    {
        if (icon is null)
        {
            return;
        }

        var ok = await _library.LaunchAsync(new AppEntry(
            icon.Shortcut.Target, icon.Name, icon.Shortcut.Kind, icon.Shortcut.IconKey));

        StatusText = ok ? string.Empty : $"Не удалось запустить «{icon.Name}».";
    }

    /// <summary>Перемещение ярлыка в ячейку сетки (drag&amp;drop).</summary>
    public void MoveTo(DesktopIconItem icon, int column, int row)
    {
        var updated = DesktopShortcutLayout.Move(
            Icons.Select(i => i.Shortcut).ToList(), icon.Id, column, row,
            GridRows, GridColumns);

        Persist(updated);
    }

    /// <summary>Удаление ярлыка с рабочего стола (приложение остаётся установленным).</summary>
    [RelayCommand]
    private void Remove(DesktopIconItem? icon)
    {
        if (icon is null)
        {
            return;
        }

        Persist(DesktopShortcutLayout.Remove(Icons.Select(i => i.Shortcut).ToList(), icon.Id));
        StatusText = $"Ярлык «{icon.Name}» удалён с рабочего стола.";
    }

    /// <summary>Закрепление приложения из лаунчера в первую свободную ячейку.</summary>
    public void PinFromLauncher(AppTileItem tile)
    {
        var entry = tile.Entry;
        var shortcut = new DesktopShortcutDto(
            Id: entry.Id,
            Name: entry.Name,
            Kind: entry.Kind,
            Target: entry.Id,
            IconKey: entry.IconPath,
            Column: 0,
            Row: 0);

        Persist(DesktopShortcutLayout.Add(
            Icons.Select(i => i.Shortcut).ToList(), shortcut, GridRows, GridColumns));

        StatusText = $"«{entry.Name}» закреплено на рабочем столе.";
    }

    /// <summary>Есть ли уже ярлык приложения (для подписи меню лаунчера).</summary>
    public bool IsPinned(AppTileItem tile)
        => Icons.Any(i => string.Equals(i.Id, tile.Entry.Id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Закрепление ярлыка рабочего стола в Dock (Stage 13.6). Использует тот же
    /// DockService, что лаунчер и чипы — путь запуска и иконка берутся из ярлыка,
    /// поэтому закрепление не расходится с остальными поверхностями.
    /// </summary>
    public void PinToDock(DesktopIconItem icon)
    {
        try
        {
            var dock = App.Services.GetRequiredService<Services.DockService>();
            dock.Pin(icon.Shortcut.Target, icon.Name, icon.Shortcut.IconKey);

            // Чип должен появиться сразу: оконных событий здесь нет.
            App.Services.GetRequiredService<TaskbarViewModel>().RefreshDock();
            StatusText = $"«{icon.Name}» закреплено в Dock.";
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось закрепить: {ex.Message}";
        }
    }

    /// <summary>Открепление ярлыка рабочего стола из Dock (Stage 13.6).</summary>
    public void UnpinFromDock(DesktopIconItem icon)
    {
        try
        {
            var dock = App.Services.GetRequiredService<Services.DockService>();
            dock.Unpin(icon.Shortcut.Target);
            App.Services.GetRequiredService<TaskbarViewModel>().RefreshDock();
            StatusText = $"«{icon.Name}» откреплено от Dock.";
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось открепить: {ex.Message}";
        }
    }

    private void Persist(IReadOnlyList<DesktopShortcutDto> shortcuts)
    {
        try
        {
            DesktopShortcutsStore.Save(StorePath, shortcuts);
            Reload();
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось сохранить ярлыки: {ex.Message}";
        }
    }
}
