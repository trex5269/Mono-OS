using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.MonoFiles.ViewModels;
using MonoDesktop.Services;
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

    // ================== Операции ==================

    private async void OnNewFolderClick(object sender, RoutedEventArgs e)
    {
        var textBox = new TextBox { PlaceholderText = "Новая папка" };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Новая папка",
            Content = textBox,
            PrimaryButtonText = "Создать",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary
            && !string.IsNullOrWhiteSpace(textBox.Text))
        {
            await ViewModel.CreateFolderAsync(textBox.Text.Trim());
        }
    }

    private async void OnRenameClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is null)
        {
            return;
        }

        var textBox = new TextBox { Text = ViewModel.SelectedEntry.Name };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Переименовать",
            Content = textBox,
            PrimaryButtonText = "Переименовать",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary
            && !string.IsNullOrWhiteSpace(textBox.Text))
        {
            await ViewModel.RenameSelectedAsync(textBox.Text.Trim());
        }
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
        => ViewModel.CopySelected();

    private void OnCutClick(object sender, RoutedEventArgs e)
        => ViewModel.CutSelected();

    private void OnPasteClick(object sender, RoutedEventArgs e)
        => ViewModel.PasteAsync(AskConflictAsync);

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is null)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Удалить в Корзину?",
            Content = $"«{ViewModel.SelectedEntry.Name}» будет перемещён в Корзину Windows.",
            PrimaryButtonText = "Удалить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteSelectedToRecycleBinAsync();
        }
    }

    private void OnCancelOperationClick(object sender, RoutedEventArgs e)
        => ViewModel.CancelOperation();

    /// <summary>Диалог конфликта: перезапись/пропуск/оба/отмена + «для всех».</summary>
    private async Task<ConflictResponse?> AskConflictAsync(ConflictInfo info)
    {
        var applyToAll = new CheckBox { Content = "Применить ко всем" };
        var keepBoth = false;

        var keepBothLink = new HyperlinkButton
        {
            Content = "Сохранить оба (новое имя)",
        };
        keepBothLink.Click += (_, _) =>
        {
            keepBoth = true;
            applyToAll.IsChecked = false;
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Файл уже существует",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = info.TargetPath,
                        TextWrapping = TextWrapping.Wrap,
                        Style = (Style)Application.Current.Resources["MonoBody"],
                    },
                    keepBothLink,
                    applyToAll,
                },
            },
            PrimaryButtonText = "Перезаписать",
            SecondaryButtonText = "Пропустить",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Close,
        };

        var result = await dialog.ShowAsync();
        if (keepBoth)
        {
            return new ConflictResponse(ConflictDecision.KeepBoth, applyToAll.IsChecked == true);
        }

        return result switch
        {
            ContentDialogResult.Primary => new ConflictResponse(
                ConflictDecision.Overwrite, applyToAll.IsChecked == true),
            ContentDialogResult.Secondary => new ConflictResponse(
                ConflictDecision.Skip, applyToAll.IsChecked == true),
            _ => new ConflictResponse(ConflictDecision.Cancel, false),
        };
    }
}
