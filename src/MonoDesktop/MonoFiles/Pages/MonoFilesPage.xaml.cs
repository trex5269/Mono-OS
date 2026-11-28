using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.Core;
using Microsoft.UI.Input;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.MonoFiles.ViewModels;
using MonoDesktop.Services;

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

    private void OnDesktopClick(object sender, RoutedEventArgs e)
        => CommunityToolkit.Mvvm.Messaging.WeakReferenceMessenger.Default
            .Send(new MonoDesktop.Messages.ShowDesktopMessage());

    private void OnAddressKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            ViewModel.NavigateToCommand.Execute(AddressBox.Text);
            e.Handled = true;
        }
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
        => ViewModel.SearchText = SearchBox.Text;

    /// <summary>Окно свойств: сведения + рекурсивная статистика папки.</summary>
    private async void OnPropertiesClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is null)
        {
            return;
        }

        var entry = ViewModel.SelectedEntry;
        var infoText = new TextBlock
        {
            Text = "Вычисление размера…",
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["MonoCaption"],
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = entry.Name,
            CloseButtonText = "Закрыть",
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    InfoRow("Тип", entry.TypeDescription),
                    InfoRow("Путь", entry.FullPath),
                    InfoRow("Размер", entry.IsFolder ? "—" : entry.SizeText),
                    InfoRow("Изменён", entry.ModifiedText),
                    infoText,
                },
            },
        };

        // Показываем окно сразу, размер папки досчитываем в фоне.
        _ = dialog.ShowAsync();

        var stats = await ViewModel.GetSelectedStatisticsAsync();
        infoText.Text = entry.IsFolder
            ? $"Содержит: {stats.FileCount} файлов, {stats.FolderCount - 1} папок · всего {MonoPathFormatter.FormatSize(stats.TotalBytes)}"
            : $"Файлов: {stats.FileCount}";
    }

    private static FrameworkElement InfoRow(string label, string value)
        => new Grid
        {
            ColumnSpacing = 16,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(120) },
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
            },
            Children =
            {
                RowLabel(label),
                RowValue(value),
            },
        };

    private static TextBlock RowLabel(string text)
        => new() { Text = text, Style = (Style)Application.Current.Resources["MonoLabel"] };

    private static TextBlock RowValue(string text)
        => new()
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["MonoBody"],
            Foreground = (Brush)Application.Current.Resources["MonoText1Brush"],
            IsTextSelectionEnabled = true,
        };

    private void OnEntrySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.SetSelectedEntries(EntriesList.SelectedItems.Cast<FileSystemEntry>());
    }

    private void OnEntriesKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var control = IsControlDown();
        if (!control)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.A:
                EntriesList.SelectAll();
                break;
            case VirtualKey.C:
                _ = ViewModel.CopySelectedAsync();
                break;
            case VirtualKey.X:
                _ = ViewModel.CutSelectedAsync();
                break;
            case VirtualKey.V:
                _ = ViewModel.PasteAsync(AskConflictAsync);
                break;
        }

        e.Handled = true;
    }

    private bool IsControlDown()
        => (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            & Windows.UI.Core.CoreVirtualKeyStates.Down) != 0;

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

    private async void OnCopyClick(object sender, RoutedEventArgs e)
        => await ViewModel.CopySelectedAsync();

    private async void OnCutClick(object sender, RoutedEventArgs e)
        => await ViewModel.CutSelectedAsync();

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

    // ================== Архивы ==================

    private void OnEntryOpenClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is not null)
        {
            ViewModel.OpenCommand.Execute(ViewModel.SelectedEntry);
        }
    }

    private async void OnExtractHereClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.SelectedIsArchive())
        {
            ViewModel.StatusText = "Выделенный элемент — не архив.";
            return;
        }

        var archiveName = System.IO.Path.GetFileNameWithoutExtension(
            ViewModel.SelectedEntry!.FullPath);
        var target = System.IO.Path.Combine(ViewModel.CurrentPath, archiveName);
        await ViewModel.ExtractArchiveAsync(target, AskConflictAsync);
    }

    private async void OnExtractToClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.SelectedIsArchive())
        {
            ViewModel.StatusText = "Выделенный элемент — не архив.";
            return;
        }

        var textBox = new TextBox
        {
            Text = System.IO.Path.Combine(ViewModel.CurrentPath,
                System.IO.Path.GetFileNameWithoutExtension(ViewModel.SelectedEntry!.FullPath)),
        };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Извлечь в папку",
            Content = textBox,
            PrimaryButtonText = "Извлечь",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary
            && !string.IsNullOrWhiteSpace(textBox.Text))
        {
            await ViewModel.ExtractArchiveAsync(textBox.Text.Trim(), AskConflictAsync);
        }
    }

    private async void OnArchiveContentsClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.SelectedIsArchive())
        {
            ViewModel.StatusText = "Выделенный элемент — не архив.";
            return;
        }

        var entries = await ViewModel.ListArchiveContentsAsync();

        var listPanel = new StackPanel { Spacing = 4 };
        foreach (var entry in entries.Take(300))
        {
            listPanel.Children.Add(new TextBlock
            {
                Text = (entry.IsFolder ? "[папка] " : string.Empty)
                    + entry.EntryPath
                    + (entry.IsFolder ? string.Empty : " · " + entry.SizeBytes + " Б"),
                FontSize = 12,
            });
        }

        var scroll = new ScrollViewer
        {
            Content = listPanel,
            MaxHeight = 400,
        };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Содержимое архива (" + entries.Count + " записей)",
            Content = scroll,
            CloseButtonText = "Закрыть",
        };

        await dialog.ShowAsync();
    }

    private void OnAddToArchiveClick(object sender, RoutedEventArgs e)
        => ViewModel.AddClipboardToArchiveAsync();

    private async void OnCompressClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.SelectedEntry is null)
        {
            ViewModel.StatusText = "Сначала выделите файл или папку.";
            return;
        }

        var nameBox = new TextBox
        {
            Text = System.IO.Path.GetFileNameWithoutExtension(ViewModel.SelectedEntry.Name) + ".zip",
        };
        var formatBox = new ComboBox { Width = 140 };
        foreach (var format in new[] { ".zip", ".7z", ".tar", ".tar.gz" })
        {
            formatBox.Items.Add(format);
        }
        formatBox.SelectedIndex = 0;

        var stack = new StackPanel { Spacing = 12, Children = { nameBox, formatBox } };

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Упаковать выделенное",
            Content = stack,
            PrimaryButtonText = "Создать",
            CloseButtonText = "Отмена",
            DefaultButton = ContentDialogButton.Primary,
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            var name = nameBox.Text.Trim();
            var format = (string)formatBox.SelectedItem;
            var archivePath = System.IO.Path.Combine(ViewModel.CurrentPath, name);
            if (System.IO.Path.GetExtension(archivePath).ToLowerInvariant() != format
                && format == ".tar.gz")
            {
                archivePath = System.IO.Path.ChangeExtension(archivePath, null) + ".tar.gz";
            }

            await ViewModel.CompressSelectedAsync(archivePath);
        }
    }
}
