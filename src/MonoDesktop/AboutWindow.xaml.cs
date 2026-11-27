using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;
using Windows.Graphics;

namespace MonoDesktop;

/// <summary>Окно «О программе»: версия, система, архитектура, права.</summary>
public sealed partial class AboutWindow : Window
{
    private const int WindowWidth = 460;
    private const int WindowHeight = 620;

    public AboutViewModel ViewModel { get; }

    public AboutWindow()
    {
        ViewModel = App.Services.GetRequiredService<AboutViewModel>();

        InitializeComponent();

        Title = "О программе — Mono OS";

        // Тема: статический срез от ThemeService (всплывающее окно живёт недолго).
        RootGrid.RequestedTheme = App.Services.GetRequiredService<ThemeService>().IsDarkThemeEffective()
            ? ElementTheme.Dark
            : ElementTheme.Light;

        ConfigureWindow();
    }

    private void ConfigureWindow()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
        }

        AppWindow.Resize(new SizeInt32(WindowWidth, WindowHeight));

        // Центр рабочей области основного дисплея.
        var workArea = DisplayArea.Primary.WorkArea;
        AppWindow.Move(new PointInt32(
            workArea.X + ((workArea.Width - WindowWidth) / 2),
            workArea.Y + ((workArea.Height - WindowHeight) / 2)));
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
        => Close();
}
