using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.MonoFiles.ViewModels;
using Windows.System;

namespace MonoDesktop.MonoFiles.Pages;

public sealed partial class MonoFilesPage : Page
{
    public FilesViewModel ViewModel { get; }

    public MonoFilesPage()
    {
        ViewModel = App.Services.GetRequiredService<FilesViewModel>();

        InitializeComponent();

        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.EnsureLoadedAsync();
        Loaded -= OnLoaded;
    }

    private void OnAddressKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.NavigateToCommand.Execute(AddressBox.Text);
            e.Handled = true;
        }
    }

    private void OnEntrySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SelectedEntry = EntriesList.SelectedItem as FileSystemEntry;
    }

    private void OnEntryDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is not null)
        {
            ViewModel.OpenCommand.Execute(ViewModel.SelectedEntry);
        }
    }
}
