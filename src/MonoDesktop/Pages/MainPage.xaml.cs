using Microsoft.UI.Xaml.Controls;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Pages;

public sealed partial class MainPage : Page
{
    public MainViewModel ViewModel { get; }

    public MainPage()
    {
        // ViewModel создаётся до InitializeComponent: x:Bind компилируется по ней.
        ViewModel = new MainViewModel(App.ThemeServiceInstance);

        InitializeComponent();

        ViewModel.Initialize();
    }
}
