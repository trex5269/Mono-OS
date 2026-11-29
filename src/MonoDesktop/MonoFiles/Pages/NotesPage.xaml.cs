using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using MonoDesktop.MonoFiles.ViewModels;
using Windows.System;

namespace MonoDesktop.MonoFiles.Pages;

/// <summary>
/// Mono Notes (Stage 9.3): список, поиск и редактор с автосохранением.
/// При уходе со страницы несохранённая правка дописывается немедленно.
/// </summary>
public sealed partial class NotesPage : Page
{
    public NotesViewModel ViewModel { get; }

    public NotesPage()
    {
        ViewModel = App.Services.GetRequiredService<NotesViewModel>();
        InitializeComponent();

        // Автосохранение из таймера обновляет список — только через UI-поток.
        ViewModel.DispatcherQueue = DispatcherQueue;
        ViewModel.Reload();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Редактор получает фокус, если заметка уже открыта.
        if (ViewModel.IsEditing)
        {
            BodyBox.Focus(FocusState.Programmatic);
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        // Уход со страницы (навигация/закрытие): дописываем правку.
        ViewModel.FlushPending();
    }

    private void OnCreateClick(object sender, RoutedEventArgs e)
    {
        ViewModel.CreateCommand.Execute(null);
        BodyBox.Focus(FocusState.Programmatic);
    }

    private void OnNoteItemClick(object sender, ItemClickEventArgs e)
        => OpenNote(e.ClickedItem as NoteListItem);

    private void OnNoteSelectionChanged(object sender, SelectionChangedEventArgs e)
        => OpenNote((sender as ListView)?.SelectedItem as NoteListItem);

    private void OpenNote(NoteListItem? item)
    {
        if (item is null)
        {
            return;
        }

        // Повторный клик по открытой заметке не сбрасывает позицию курсора.
        if (ViewModel.IsEditingNote(item.Id))
        {
            return;
        }

        ViewModel.BeginEdit(item);
        BodyBox.Focus(FocusState.Programmatic);
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
        => ViewModel.DeleteCommand.Execute(
            (sender as FrameworkElement)?.DataContext as NoteListItem);

    private void OnSaveClick(object sender, RoutedEventArgs e)
        => ViewModel.FlushPending();

    /// <summary>Ctrl+S — немедленная запись.</summary>
    private void OnBodyKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = Microsoft.UI.Input.InputKeyboardSource
            .GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        if (ctrl && e.Key == VirtualKey.S)
        {
            ViewModel.FlushPending();
            e.Handled = true;
        }
    }
}
