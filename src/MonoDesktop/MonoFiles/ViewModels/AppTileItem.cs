using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using MonoDesktop.MonoFiles.Services;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>Плитка приложения в лаунчере: готовые ImageSource/Visibility для x:Bind
/// (x:Bind-функции в DataTemplate ломают XAML-компилятор WinAppSDK 2.7 на ru-локали).</summary>
public partial class AppTileItem : ObservableObject
{
    public AppEntry Entry { get; }

    public string Name => Entry.Name;

    public string Initial => Entry.Initial;

    /// <summary>Глиф встроенного приложения Mono (пусто — рисуем Initial).</summary>
    public string Glyph => Entry.Glyph;

    public ImageSource? Icon { get; }

    public AppTileItem(AppEntry entry)
    {
        Entry = entry;
        Icon = LoadIcon(entry.IconPath);
    }

    public Visibility IconVisibility
        => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    public bool HasGlyph => string.IsNullOrEmpty(Entry.Glyph) is false;

    /// <summary>Mono Web: вместо глифа рисуется фирменный векторный знак (Stage 13.4).</summary>
    public bool IsMonoWeb
        => string.Equals(
            Entry.Id, MonoDesktop.Core.MonoAppCatalog.BrowserId, StringComparison.OrdinalIgnoreCase);

    public Visibility MonoWebVisibility
        => IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Глиф вместо монограммы (встроенные приложения Mono).</summary>
    public Visibility GlyphVisibility
        => Icon is null && HasGlyph && !IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Монограмма: нет ни иконки, ни глифа, ни фирменного знака.</summary>
    public Visibility FallbackVisibility
        => Icon is null && !HasGlyph && !IsMonoWeb ? Visibility.Visible : Visibility.Collapsed;

    private static ImageSource? LoadIcon(string iconPath)
    {
        try
        {
            if (string.IsNullOrEmpty(iconPath) || !File.Exists(iconPath))
            {
                return null;
            }

            return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(iconPath));
        }
        catch
        {
            return null;
        }
    }
}
