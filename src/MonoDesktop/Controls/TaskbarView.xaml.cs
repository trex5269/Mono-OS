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

    private void OnAppsClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleAppLibraryMessage());

    private void OnFilesClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.OpenMonoFilesMessage());

    private void OnSwitcherClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ToggleSwitcherMessage());

    private void OnDesktopClick(object sender, RoutedEventArgs e)
        => WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ShowDesktopMessage());

    private void OnWindowButtonClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is MonoDesktop.ViewModels.TaskbarWindowItem item)
        {
            ViewModel.ActivateOrMinimizeCommand.Execute(item);
        }
    }

    private static MonoDesktop.ViewModels.TaskbarWindowItem? WindowItemFromTag(object sender)
        => (sender as FrameworkElement)?.Tag as MonoDesktop.ViewModels.TaskbarWindowItem;

    private void OnWindowMinimizeClick(object sender, RoutedEventArgs e)
    {
        var item = WindowItemFromTag(sender);
        if (item is not null)
        {
            ViewModel.MinimizeWindowCommand.Execute(item);
        }
    }

    private void OnWindowMaximizeClick(object sender, RoutedEventArgs e)
    {
        var item = WindowItemFromTag(sender);
        if (item is not null)
        {
            ViewModel.MaximizeWindowCommand.Execute(item);
        }
    }

    private void OnWindowCloseClick(object sender, RoutedEventArgs e)
    {
        var item = WindowItemFromTag(sender);
        if (item is not null)
        {
            ViewModel.CloseWindowCommand.Execute(item);
        }
    }
}
