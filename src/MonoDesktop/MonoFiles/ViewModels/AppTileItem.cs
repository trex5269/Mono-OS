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

    public ImageSource? Icon { get; }

    public AppTileItem(AppEntry entry)
    {
        Entry = entry;
        Icon = LoadIcon(entry.IconPath);
    }

    public Visibility IconVisibility
        => Icon is null ? Visibility.Collapsed : Visibility.Visible;

    public Visibility FallbackVisibility
        => Icon is null ? Visibility.Visible : Visibility.Collapsed;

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
