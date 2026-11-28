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
}
