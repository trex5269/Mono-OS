using Microsoft.UI.Xaml.Controls;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Pages;

public sealed partial class DesktopPage : Page
{
    public DesktopViewModel ViewModel { get; }

    public DesktopPage()
    {
        ViewModel = new DesktopViewModel();

        InitializeComponent();

        ViewModel.Initialize();
    }
}
