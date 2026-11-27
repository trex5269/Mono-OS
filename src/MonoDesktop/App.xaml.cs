using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.Pages;
using MonoDesktop.Services;

namespace MonoDesktop;

public partial class App : Application
{
    /// <summary>Единый для приложения сервис тем (простой аналог DI-синглтона до внедрения контейнера).</summary>
    public static ThemeService ThemeServiceInstance { get; } = new();

    private Window? _mainWindow;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var rootFrame = new Frame();

        // Тема загружается ДО создания страниц: MainPage при инициализации
        // ViewModel читает CurrentTheme (иначе увидит Default вместо сохранённой темы).
        ThemeServiceInstance.Initialize(themeRoot: rootFrame);

        rootFrame.Navigate(typeof(MainPage));

        _mainWindow = new Window
        {
            Title = "Mono OS",
            Content = rootFrame,
        };

        _mainWindow.Activate();
    }
}
