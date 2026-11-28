using System;
using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Archives;
using MonoDesktop.MonoFiles.Services;
using MonoDesktop.MonoFiles.Models;
using MonoDesktop.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>ViewModel Mono Files: навигация, список, открытие, операции.</summary>
public partial class FilesViewModel : ObservableObject
{
    private readonly FileOperationsService _fileOperations;
    private readonly ArchiveService _archiveService;
    private readonly Stack<string> _backHistory = new();
    private List<FileSystemEntry> _allEntries = new();

    private IReadOnlyList<string>? _clipboardPaths;
    private bool _clipboardIsCut;
    private DataPackageOperation _clipboardOperation;
    private CancellationTokenSource? _operationCts;

    public FilesViewModel(
        FileOperationsService fileOperations,
        ArchiveService archiveService,
        MonoSettingsService settings,
        SessionStateService session)
    {
        _fileOperations = fileOperations;
        _archiveService = archiveService;
        _session = session;
        Entries = new ObservableCollection<FileSystemEntry>();

        // Стартовая папка: восстановленная из сессии (приоритет) или из настроек (Stage 8.2.3).
        CurrentPath = session.PendingFilesStartPath ?? settings.FilesStartFolder;
    }

    private readonly SessionStateService _session;

    /// <summary>Текущий адрес (папка или «::{Drives}»).</summary>
    [ObservableProperty]
    public partial string CurrentPath { get; set; }

    /// <summary>Элементы текущей папки.</summary>
    [ObservableProperty]
    public partial ObservableCollection<FileSystemEntry> Entries { get; set; }

    /// <summary>Строка состояния: количество/ошибки/загрузка.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>Поисковый запрос — мгновенный фильтр текущей папки.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Выделенный элемент.</summary>
    [ObservableProperty]
    public partial FileSystemEntry? SelectedEntry { get; set; }

    public IReadOnlyList<FileSystemEntry> SelectedEntries { get; private set; }
        = Array.Empty<FileSystemEntry>();

    public void SetSelectedEntries(IEnumerable<FileSystemEntry> entries)
    {
        SelectedEntries = entries.ToList();
        SelectedEntry = SelectedEntries.FirstOrDefault();
        OnPropertyChanged(nameof(HasClipboard));
    }

    /// <summary>Выполняется длительная операция (копирование/перемещение).</summary>
    [ObservableProperty]
    public partial bool IsOperationActive { get; set; }

    /// <summary>Процент выполнения операции.</summary>
    [ObservableProperty]
    public partial double OperationPercent { get; set; }

    /// <summary>Есть что вставить из буфера Mono Files.</summary>
    public bool HasClipboard => _clipboardPaths is { Count: > 0 };

    /// <summary>Загружает начальную папку при первом открытии страницы.</summary>
    public async System.Threading.Tasks.Task EnsureLoadedAsync()
    {
        if (Entries.Count == 0)
        {
            await LoadAsync(CurrentPath, pushCurrent: false);
        }

        ReportInterruptedOperations();
    }

    /// <summary>
    /// Честный отчёт о прерванных операциях прошлого сеанса (Stage 8.4.5):
    /// только сообщение, никаких автоматических действий с файлами.
    /// </summary>
    private void ReportInterruptedOperations()
    {
        try
        {
            var entries = OperationJournal.Load(MonoDataPaths.Default.OperationsFile);
            var interrupted = OperationJournal.FindInterrupted(entries);
            if (interrupted.Count == 0)
            {
                return;
            }

            // Осиротевшие temp-файлы копирования — только подсчёт (не удаляются).
            var orphanCount = interrupted
                .Where(e => e.Kind != FileOperationKind.Delete)
                .Select(e => e.Target)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Sum(target => OperationJournal.CountOrphanTempFiles(target));

            var notice = OperationJournal.DescribeInterrupted(interrupted);
            if (orphanCount > 0)
            {
                notice += $" Обнаружено незавершённых временных файлов копирования: {orphanCount} (не удаляются автоматически).";
            }

            StatusText = notice;

            // Сообщение не повторяется при следующем запуске.
            OperationJournal.MarkInterruptedAsReported(
                MonoDataPaths.Default.OperationsFile,
                interrupted.Select(e => e.Id).ToList());
        }
        catch (Exception)
        {
            // Журнал недоступен — отчёт не критичен для работы менеджера.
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

    // ================== Поиск (Stage 5.3) ==================

    partial void OnSearchTextChanged(string value)
        => ApplyFilter();

    /// <summary>Каждая смена папки обновляет кэш сессии (Stage 8.2).</summary>
    partial void OnCurrentPathChanged(string value)
        => _session.UpdateFilesPath(value);

    /// <summary>Фильтр текущего списка по подстроке имени (без учёта регистра).</summary>
    private void ApplyFilter()
    {
        var filtered = _allEntries
            .Where(entry => MonoPathMatcher.Matches(entry.Name, SearchText))
            .ToList();

        Entries = new ObservableCollection<FileSystemEntry>(filtered);
        StatusText = SearchText.Length > 0
            ? $"Совпадений: {filtered.Count} из {_allEntries.Count}"
            : $"{filtered.Count} элем.";
    }

    /// <summary>
    /// Глубокий поиск по подпапкам: лимит 200 результатов, глубина ≤ 6,
    /// отменяется как обычная операция.
    /// </summary>
    [RelayCommand]
    private async Task DeepSearchAsync()
    {
        if (CurrentPath == FileOperationsService.DrivesRoot
            || string.IsNullOrWhiteSpace(SearchText))
        {
            StatusText = "Введите запрос и откройте папку (не список дисков).";
            return;
        }

        _operationCts = new CancellationTokenSource();
        IsOperationActive = true;
        StatusText = $"Поиск «{SearchText.Trim()}» в подпапках…";

        try
        {
            var results = await _fileOperations.SearchRecursiveAsync(
                CurrentPath, SearchText.Trim(), _operationCts.Token);

            _allEntries = results.ToList();
            Entries = new ObservableCollection<FileSystemEntry>(results);
            StatusText = $"Найдено {results.Count} по «{SearchText.Trim()}» (подпапки, лимит 200).";
        }
        catch (OperationCanceledException)
        {
            StatusText = "Поиск отменён.";
        }
        finally
        {
            IsOperationActive = false;
            _operationCts.Dispose();
            _operationCts = null;
        }
    }

    /// <summary>Статистика выделенного элемента для окна свойств.</summary>
    public async System.Threading.Tasks.Task<FileOperationsService.EntryStatistics>
        GetSelectedStatisticsAsync()
    {
        if (SelectedEntry is null)
        {
            return new FileOperationsService.EntryStatistics(0, 0, 0);
        }

        return await _fileOperations.GetStatisticsAsync(SelectedEntry.FullPath);
    }

    // ================== Операции (Stage 5.2) ==================

    /// <summary>Создание папки (имя собрано на UI).</summary>
    public async System.Threading.Tasks.Task CreateFolderAsync(string folderName)
    {
        try
        {
            await _fileOperations.CreateFolderAsync(CurrentPath, folderName);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }

    /// <summary>Переименование выделенного элемента.</summary>
    public async System.Threading.Tasks.Task RenameSelectedAsync(string newName)
    {
        if (SelectedEntry is null)
        {
            return;
        }

        try
        {
            await _fileOperations.RenameAsync(SelectedEntry.FullPath, newName);
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }

    /// <summary>Удаление выделенного в Корзину (подтверждение — на UI).</summary>
    public async System.Threading.Tasks.Task DeleteSelectedToRecycleBinAsync()
    {
        if (SelectedEntry is null)
        {
            return;
        }

        try
        {
            await _fileOperations.DeleteAsync(
                new[] { SelectedEntry.FullPath }, toRecycleBin: true);
            StatusText = $"Удалено в Корзину: {SelectedEntry.Name}";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }

    /// <summary>Копирует все выбранные элементы в системный Windows clipboard.</summary>
    public Task CopySelectedAsync() => SetClipboardAsync(DataPackageOperation.Copy);

    /// <summary>Вырезает все выбранные элементы в системный Windows clipboard.</summary>
    public Task CutSelectedAsync() => SetClipboardAsync(DataPackageOperation.Move);

    private async Task SetClipboardAsync(DataPackageOperation operation)
    {
        var paths = SelectedEntries.Count > 0
            ? SelectedEntries.Select(entry => entry.FullPath).ToList()
            : SelectedEntry is null ? new List<string>() : new List<string> { SelectedEntry.FullPath };
        if (paths.Count == 0)
        {
            return;
        }

        var items = new List<IStorageItem>();
        foreach (var path in paths)
        {
            if (File.Exists(path))
            {
                items.Add(await StorageFile.GetFileFromPathAsync(path));
            }
            else if (Directory.Exists(path))
            {
                items.Add(await StorageFolder.GetFolderFromPathAsync(path));
            }
        }

        if (items.Count == 0)
        {
            return;
        }

        var package = new DataPackage { RequestedOperation = operation };
        package.SetStorageItems(items);
        Clipboard.SetContent(package);
        _clipboardPaths = paths;
        _clipboardIsCut = operation == DataPackageOperation.Move;
        _clipboardOperation = operation;
        StatusText = operation == DataPackageOperation.Move
            ? $"Вырезано элементов: {items.Count}"
            : $"Скопировано элементов: {items.Count}";
    }

    /// <summary>
    /// Вставить из буфера. Конфликты решает пользователь (колбэк из UI),
    /// прогресс и отмена — через свойства ViewModel.
    /// </summary>
    public async System.Threading.Tasks.Task PasteAsync(
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict)
    {
        await LoadSystemClipboardAsync();
        if (_clipboardPaths is null || _clipboardPaths.Count == 0)
        {
            StatusText = "Буфер обмена пуст.";
            return;
        }

        _operationCts = new CancellationTokenSource();
        IsOperationActive = true;
        OperationPercent = 0;

        var progress = new Progress<FileOperationProgress>(p =>
        {
            OperationPercent = p.Percent;
            StatusText = $"Файл: {p.CurrentItem}";
        });

        try
        {
            if (_clipboardIsCut)
            {
                await _fileOperations.MoveItemsAsync(
                    _clipboardPaths, CurrentPath, ConflictPolicy.Ask,
                    askConflict, progress, _operationCts.Token);
            }
            else
            {
                await _fileOperations.CopyItemsAsync(
                    _clipboardPaths, CurrentPath, ConflictPolicy.Ask,
                    askConflict, progress, _operationCts.Token);
            }

            StatusText = _clipboardIsCut ? "Перемещено." : "Скопировано.";
            if (_clipboardIsCut)
            {
                _clipboardPaths = null;
            }

            await RefreshAsync();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Операция отменена.";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
            await RefreshAsync();
        }
        finally
        {
            IsOperationActive = false;
            _operationCts.Dispose();
            _operationCts = null;
        }
    }

    private async Task LoadSystemClipboardAsync()
    {
        try
        {
            var package = Clipboard.GetContent();
            if (!package.Contains(StandardDataFormats.StorageItems))
            {
                return;
            }

            var items = await package.GetStorageItemsAsync();
            var paths = items.Select(item => item.Path).Where(path => !string.IsNullOrWhiteSpace(path)).ToList();
            if (paths.Count == 0)
            {
                return;
            }

            _clipboardPaths = paths;
            _clipboardOperation = package.RequestedOperation;
            _clipboardIsCut = _clipboardOperation == DataPackageOperation.Move;
        }
        catch (Exception ex)
        {
            StatusText = $"Не удалось прочитать буфер обмена: {ex.Message}";
        }
    }

    /// <summary>Отмена текущей операции.</summary>
    public void CancelOperation()
        => _operationCts?.Cancel();

    // ================== Архивы (Stage 5.4/5.5) ==================

    /// <summary>Является ли выделенный элемент поддерживаемым архивом.</summary>
    public bool SelectedIsArchive()
    {
        if (SelectedEntry is null)
        {
            return false;
        }

        var extension = Path.GetExtension(SelectedEntry.FullPath);
        return _archiveService.CanRead(extension)
               && ArchiveService.ReadableExtensions.Contains(
                   extension, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Содержимое архива (для диалога просмотра).</summary>
    public async System.Threading.Tasks.Task<IReadOnlyList<ArchiveEntryInfo>>
        ListArchiveContentsAsync()
    {
        if (SelectedEntry is null)
        {
            return Array.Empty<ArchiveEntryInfo>();
        }

        return await _archiveService.ListAsync(SelectedEntry.FullPath);
    }

    /// <summary>Извлечь выделенный архив в targetDirectory (прогресс/отмена/конфликты).</summary>
    public async System.Threading.Tasks.Task ExtractArchiveAsync(
        string targetDirectory,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict)
    {
        if (SelectedEntry is null)
        {
            return;
        }

        _operationCts = new CancellationTokenSource();
        IsOperationActive = true;
        OperationPercent = 0;

        var progress = new Progress<FileOperationProgress>(p =>
        {
            OperationPercent = p.Percent;
            StatusText = $"Извлечение: {p.CurrentItem}";
        });

        try
        {
            var result = await _archiveService.ExtractAsync(
                SelectedEntry.FullPath, targetDirectory,
                entriesToExtract: null, askConflict, progress, _operationCts.Token);

            StatusText = result.SkippedUnsafePaths.Count > 0
                ? $"Извлечено {result.ExtractedCount}; пропущено небезопасных путей: {result.SkippedUnsafePaths.Count}"
                : $"Извлечено {result.ExtractedCount} в {targetDirectory}";

            await RefreshAsync();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Извлечение отменено.";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка извлечения: {ex.Message}";
        }
        finally
        {
            IsOperationActive = false;
            _operationCts.Dispose();
            _operationCts = null;
        }
    }

    /// <summary>
    /// Добавить файлы из буфера Mono Files в выделенный архив
    /// (только форматы с поддержкой добавления, например ZIP).
    /// </summary>
    public async System.Threading.Tasks.Task AddClipboardToArchiveAsync()
    {
        if (!SelectedIsArchive())
        {
            StatusText = "Выделенный элемент — не архив.";
            return;
        }

        if (_clipboardPaths is null || _clipboardPaths.Count == 0)
        {
            StatusText = "Буфер Mono Files пуст — скопируйте файлы сначала.";
            return;
        }

        try
        {
            await _archiveService.AddToArchiveAsync(
                SelectedEntry!.FullPath, _clipboardPaths, null);
            StatusText = $"Добавлено {_clipboardPaths.Count} в архив.";
        }
        catch (NotSupportedException ex)
        {
            StatusText = ex.Message;
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка: {ex.Message}";
        }
    }

    /// <summary>Упаковать выделенный элемент в архив (путь включает формат).</summary>
    public async System.Threading.Tasks.Task CompressSelectedAsync(string archivePath)
    {
        if (SelectedEntry is null)
        {
            return;
        }

        _operationCts = new CancellationTokenSource();
        IsOperationActive = true;
        OperationPercent = 0;

        var progress = new Progress<FileOperationProgress>(p =>
        {
            OperationPercent = p.Percent;
            StatusText = $"Упаковка: {p.CurrentItem}";
        });

        try
        {
            await _archiveService.CreateAsync(
                archivePath, new[] { SelectedEntry.FullPath },
                progress, _operationCts.Token);

            StatusText = $"Создан архив: {archivePath}";
            await RefreshAsync();
        }
        catch (NotSupportedException ex)
        {
            StatusText = ex.Message;
        }
        catch (OperationCanceledException)
        {
            StatusText = "Упаковка отменена.";
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            StatusText = $"Ошибка упаковки: {ex.Message}";
        }
        finally
        {
            IsOperationActive = false;
            _operationCts.Dispose();
            _operationCts = null;
        }
    }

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
            _allEntries = items.ToList();
            SearchText = string.Empty;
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
