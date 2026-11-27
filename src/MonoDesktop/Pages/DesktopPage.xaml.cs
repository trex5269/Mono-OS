using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Pages;

public sealed partial class DesktopPage : Page
{
    public DesktopViewModel ViewModel { get; }

    public DesktopPage()
    {
        ViewModel = App.Services.GetRequiredService<DesktopViewModel>();

        InitializeComponent();

        ViewModel.Initialize();
    }
}
