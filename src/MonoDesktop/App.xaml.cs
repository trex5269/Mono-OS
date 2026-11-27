using Microsoft.UI.Xaml;
using MonoDesktop.Services;

namespace MonoDesktop;

public partial class App : Application
{
    /// <summary>Единый для приложения сервис тем (простой аналог DI-синглтона до внедрения контейнера).</summary>
    public static ThemeService ThemeServiceInstance { get; } = new();

    private ShellWindow? _shellWindow;

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (_shellWindow is null)
        {
            _shellWindow = new ShellWindow();
        }

        _shellWindow.Activate();
    }
}
