using CommunityToolkit.Mvvm.Messaging;
using Microsoft.UI.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop.Controls;

public sealed partial class TaskbarView : UserControl
{
    public TaskbarViewModel ViewModel { get; }

    public TaskbarView()
    {
        // Централизованный DI: ViewModel из App.Services.
        ViewModel = App.Services.GetRequiredService<TaskbarViewModel>();

        InitializeComponent();

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Initialize();
        Loaded -= OnLoaded;
    }

    private void OnAboutClick(object sender, RoutedEventArgs e)
    {
        // Меню закрывается автоматически при нажатии пункта.
        new AboutWindow().Activate();
    }

    private void OnFilesClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.OpenMonoFilesMessage());

    private void OnDesktopClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ShowDesktopMessage());
}
