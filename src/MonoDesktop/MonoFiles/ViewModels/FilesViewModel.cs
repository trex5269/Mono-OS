using System;
using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>ViewModel Mono Files: навигация, список, открытие элементов.</summary>
public partial class FilesViewModel : ObservableObject
{
    private readonly FileOperationsService _fileOperations;
    private readonly Stack<string> _backHistory = new();

    public FilesViewModel(FileOperationsService fileOperations)
    {
        _fileOperations = fileOperations;
        Entries = new ObservableCollection<FileSystemEntry>();
        CurrentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>Текущий адрес (папка или «::{Drives}»).</summary>
    [ObservableProperty]
    public partial string CurrentPath { get; set; }

    /// <summary>Элементы текущей папки.</summary>
    [ObservableProperty]
    public partial ObservableCollection<FileSystemEntry> Entries { get; set; }

    /// <summary>Строка состояния: количество/ошибки/загрузка.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Выделенный элемент (для будущих операций Stage 5.2+).</summary>
    [ObservableProperty]
    public partial FileSystemEntry? SelectedEntry { get; set; }

    /// <summary>Загружает начальную папку при первом открытии страницы.</summary>
    public async System.Threading.Tasks.Task EnsureLoadedAsync()
    {
        if (Entries.Count == 0)
        {
            await LoadAsync(CurrentPath, pushCurrent: false);
        }
    }

    [RelayCommand]
    private async Task NavigateToAsync(string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            await LoadAsync(path, pushCurrent: true);
        }
    }

    [RelayCommand]
    private async Task UpAsync()
    {
        if (CurrentPath == FileOperationsService.DrivesRoot)
        {
            return;
        }

        var parent = Directory.GetParent(CurrentPath)?.FullName
            ?? FileOperationsService.DrivesRoot;
        await LoadAsync(parent, pushCurrent: true);
    }

    [RelayCommand]
    private Task RefreshAsync()
        => LoadAsync(CurrentPath, pushCurrent: false);

    [RelayCommand]
    private async Task BackAsync()
    {
        if (_backHistory.Count > 0)
        {
            var previous = _backHistory.Pop();
            await LoadAsync(previous, pushCurrent: false);
        }
    }

    [RelayCommand]
    private async Task OpenAsync(FileSystemEntry? entry)
    {
        if (entry is null)
        {
            return;
        }

        if (entry.IsFolder)
        {
            await LoadAsync(entry.FullPath, pushCurrent: true);
            return;
        }

        StatusText = await _fileOperations.OpenFileWithDefaultAppAsync(entry.FullPath)
            ? string.Empty
            : $"Не удалось открыть «{entry.Name}» в стандартном приложении.";
    }

    /// <summary>Готовит Back: можно ли вернуться (для состояния кнопки).</summary>
    public bool CanGoBack => _backHistory.Count > 0;

    private async System.Threading.Tasks.Task LoadAsync(string path, bool pushCurrent)
    {
        try
        {
            StatusText = "Загрузка…";

            var items = await _fileOperations.ListDirectoryAsync(path);

            if (pushCurrent && CurrentPath != path)
            {
                _backHistory.Push(CurrentPath);
            }

            CurrentPath = path;
            Entries = new ObservableCollection<FileSystemEntry>(items);
            StatusText = $"{items.Count} элем.";
        }
        catch (Exception ex) when (ex is IOException
                                   or UnauthorizedAccessException
                                   or DirectoryNotFoundException)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }
}
