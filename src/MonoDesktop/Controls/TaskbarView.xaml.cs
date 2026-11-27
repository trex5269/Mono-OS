using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Controls;

public sealed partial class TaskbarView : UserControl
{
    public TaskbarViewModel ViewModel { get; }

    public TaskbarView()
    {
        ViewModel = new TaskbarViewModel(App.ThemeServiceInstance);

        InitializeComponent();

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Initialize(DispatcherQueue.GetForCurrentThread());
        Loaded -= OnLoaded;
    }
}
