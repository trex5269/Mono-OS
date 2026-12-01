using Microsoft.UI.Xaml;
using MonoDesktop.Core;
using Microsoft.UI.Xaml.Media;

namespace MonoDesktop.ViewModels;

/// <summary>Кнопка окна/закрепления в полосе дока (пересоздаётся при каждом rebuild).</summary>
public sealed class DockChipItem
{
    public DockChipItem(DockItem item)
    {
        WindowKey = item.WindowKey;
        LaunchPath = item.LaunchPath;
        Name = item.Name;
        IsPinned = item.IsPinned;
        IsRunning = item.IsRunning;
        IsActive = item.IsActive;
        WindowCount = item.WindowCount;

        try
        {
            Icon = string.IsNullOrEmpty(item.IconPath) || !System.IO.File.Exists(item.IconPath)
                ? null
                : new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(item.IconPath));
        }
        catch
        {
            Icon = null;
        }
    }

    /// <summary>hwnd окна; null — закрепление без запущенного окна.</summary>
    public long? WindowKey { get; }

    /// <summary>Путь запуска (exe/lnk) или exe-путь окна.</summary>
    public string LaunchPath { get; }

    public string Name { get; }

    /// <summary>Первая буква имени для fallback-чипа без иконки.</summary>
    public string Initial
        => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();

    /// <summary>Глиф встроенного приложения Mono (Stage 9.2); пусто — нет.</summary>
    public string Glyph => MonoAppCatalog.Find(LaunchPath)?.Glyph ?? string.Empty;

    public Microsoft.UI.Xaml.Media.ImageSource? Icon { get; }

    public string ToolTipText => WindowCount > 1 ? $"{Name} · окон: {WindowCount}" : Name;

    public Visibility MultipleWindowsIndicatorVisibility
        => WindowCount > 1 ? Visibility.Visible : Visibility.Collapsed;

    public bool IsPinned { get; }

    public bool IsRunning { get; }

    public bool IsActive { get; }

    public int WindowCount { get; }

    /// <summary>Встроенное приложение Mono: чип без окна открывается в оболочке.</summary>
    public bool IsMonoApp => MonoAppCatalog.IsMonoApp(LaunchPath);

    /// <summary>
    /// Mono Web: вместо глифа семейства MDL2 рисуется фирменный векторный
    /// знак (Stage 13.4). Comparer — по Id из каталога, поэтому ярлыки и
    /// закрепления старых версий тоже получают новую иконку.
    /// </summary>
    public bool IsMonoWeb => string.Equals(
        MonoAppCatalog.Find(LaunchPath)?.Id,
        MonoAppCatalog.BrowserId,
        StringComparison.OrdinalIgnoreCase);

    public Visibility MonoWebVisibility
        => IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Можно ли запустить (закрепление без окна).</summary>
    public bool CanLaunch => WindowKey is null;

    /// <summary>Есть живое окно — доступны оконные операции.</summary>
    public bool HasWindow => WindowKey is not null;

    /// <summary>Можно закрепить: живое окно или открытое приложение Mono.</summary>
    public bool CanPin => (HasWindow || (IsMonoApp && IsRunning)) && !IsPinned;

    /// <summary>Можно открепить.</summary>
    public bool CanUnpin => IsPinned;

    public Visibility IconVisibility
        => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Глиф вместо иконки/буквы (встроенные приложения Mono).</summary>
    public Visibility GlyphVisibility
        => Icon is null && Glyph.Length > 0 && !IsMonoWeb
            ? Visibility.Visible : Visibility.Collapsed;

    public Visibility FallbackVisibility
        => Icon is null && Glyph.Length == 0 && !IsMonoWeb
            ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Индикатор запущенного окна (полоска снизу).</summary>
    public Visibility RunningIndicatorVisibility
        => IsRunning ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Индикатор активного окна — акцент вместо обычной полоски.</summary>
    public Visibility ActiveIndicatorVisibility
        => IsRunning && IsActive ? Visibility.Visible : Visibility.Collapsed;

    public Visibility InactiveIndicatorVisibility
        => IsRunning && !IsActive ? Visibility.Visible : Visibility.Collapsed;
}
