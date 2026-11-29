using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using MonoDesktop.MonoFiles.ViewModels;

namespace MonoDesktop.MonoFiles.Pages;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; }

    public SettingsPage()
    {
        ViewModel = App.Services.GetRequiredService<SettingsViewModel>();
        InitializeComponent();
        Loaded += (_, _) => ViewModel.Load();
    }

    private void OnSaveFolderClick(object sender, RoutedEventArgs e)
        => ViewModel.SaveFilesStartFolderCommand.Execute(null);

    /// <summary>Возврат на рабочий стол (Esc делает то же на уровне оболочки).</summary>
    private void OnDesktopClick(object sender, RoutedEventArgs e)
        => CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ShowDesktopMessage());
}
