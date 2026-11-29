using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>
/// Элемент списка заметок: готовые строки/видимость для x:Bind (без функций
/// в DataTemplate — ограничение XAML-компилятора WinAppSDK 2.7).
/// </summary>
public sealed class NoteListItem
{
    public NoteListItem(NoteDto note)
    {
        Note = note;
    }

    public NoteDto Note { get; }

    public string Id => Note.Id;

    public string Title => Note.Title;

    /// <summary>Первая строка тела без заголовка (превью).</summary>
    public string Preview
    {
        get
        {
            var lines = NotesLogic.BodyLines(Note.Body)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0)
                .ToList();

            var body = lines.Count > 1 ? string.Join("  ", lines.Skip(1)) : string.Empty;
            if (body.Length == 0)
            {
                return "Пустая заметка";
            }

            return body.Length <= 70 ? body : body[..70].TrimEnd() + "…";
        }
    }

    /// <summary>Дата изменения «dd.MM.yyyy HH:mm» (локальное время).</summary>
    public string UpdatedText
    {
        get
        {
            if (!DateTime.TryParse(Note.UpdatedUtc, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var utc))
            {
                return string.Empty;
            }

            return utc.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
        }
    }
}

/// <summary>
/// Mono Notes (Stage 9.3): список + поиск + редактор с автосохранением.
/// Защита данных: правка пишется на диск с задержкой (debounce), ошибка записи
/// НЕ теряет текст в памяти и показывается пользователю; при неудаче —
/// повторная попытка при следующем изменении и при закрытии страницы.
/// </summary>
public partial class NotesViewModel : ObservableObject
{
    /// <summary>Задержка автосохранения после последнего нажатия клавиши.</summary>
    public const int AutosaveDelayMs = 700;

    private readonly string _storePath;
    private readonly Func<DateTime> _clock;
    private readonly object _gate = new();

    private List<NoteDto> _all = new();
    private string? _editingId;

    /// <summary>Автосохранение недоступно в юнит-тестах без UI — отключается вызывающим.</summary>
    public bool AutosaveEnabled { get; set; } = true;

    public NotesViewModel() : this(MonoDataPaths.Default.NotesFile, () => DateTime.UtcNow)
    {
    }

    public NotesViewModel(string storePath, Func<DateTime> clock)
    {
        _storePath = storePath;
        _clock = clock;
        Reload();
    }

    /// <summary>Отфильтрованный и отсортированный список для UI.</summary>
    public ObservableCollection<NoteListItem> Notes { get; } = new();

    /// <summary>Поисковый запрос.</summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>Текст редактора (текущая заметка).</summary>
    [ObservableProperty]
    public partial string EditorText { get; set; } = string.Empty;

    /// <summary>Есть открытая заметка.</summary>
    [ObservableProperty]
    public partial bool IsEditing { get; set; }

    /// <summary>Заголовок редактора.</summary>
    [ObservableProperty]
    public partial string EditorTitle { get; set; } = string.Empty;

    /// <summary>Статус (сохранено/ошибка/сколько заметок).</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = string.Empty;

    /// <summary>true — есть несохранённые изменения.</summary>
    [ObservableProperty]
    public partial bool IsDirty { get; set; }

    /// <summary>Текст ошибки записи (пусто — нет).</summary>
    [ObservableProperty]
    public partial string SaveErrorText { get; set; } = string.Empty;

    /// <summary>Видимость пустого состояния списка.</summary>
    public bool HasNoNotes => Notes.Count == 0;

    /// <summary>Читает заметки с диска. Не бросает: повреждение показывается в статусе.</summary>
    public void Reload()
    {
        try
        {
            var (notes, status) = NotesStore.Load(_storePath);
            _all = NotesLogic.Normalize(notes, _clock());

            StatusText = status switch
            {
                VersionedFileStatus.FromBackup => "Заметки восстановлены из резервной копии.",
                VersionedFileStatus.Corrupt => "Файл заметок повреждён — показаны пустые данные, файл сохранён рядом.",
                VersionedFileStatus.Unavailable => "Файл заметок недоступен (заблокирован).",
                VersionedFileStatus.UnknownVersion => "Файл заметок создан более новой версией Mono.",
                _ => string.Empty,
            };
        }
        catch (Exception ex)
        {
            _all = new List<NoteDto>();
            StatusText = $"Не удалось прочитать заметки: {ex.Message}";
        }

        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    /// <summary>Открыта ли на редактирование именно эта заметка.</summary>
    public bool IsEditingNote(string? id)
        => IsEditing && id is not null
           && string.Equals(_editingId, id, StringComparison.Ordinal);

    /// <summary>Открывает заметку в редакторе (сначала сохраняет предыдущую правку).</summary>
    public void BeginEdit(NoteListItem? item)
    {
        if (item is null)
        {
            return;
        }

        FlushPending();

        _editingId = item.Id;
        EditorText = item.Note.Body;
        EditorTitle = item.Note.Title;
        IsEditing = true;
        IsDirty = false;
        SaveErrorText = string.Empty;
        StatusText = string.Empty;
    }

    /// <summary>Новая заметка сразу в редакторе.</summary>
    [RelayCommand]
    private void Create()
    {
        FlushPending();

        var note = NotesLogic.Create(string.Empty, _clock());
        _all.Add(note);
        PersistNow();

        _editingId = note.Id;
        EditorText = string.Empty;
        EditorTitle = note.Title;
        IsEditing = true;
        IsDirty = false;
        ApplyFilter();
    }

    /// <summary>Удаление заметки (из списка и с диска).</summary>
    [RelayCommand]
    private void Delete(NoteListItem? item)
    {
        if (item is null)
        {
            return;
        }

        _all = NotesLogic.Remove(_all, item.Id);
        if (_editingId == item.Id)
        {
            CloseEditor();
        }

        PersistNow();
        ApplyFilter();
        StatusText = $"Заметка «{item.Title}» удалена.";
    }

    /// <summary>Закрывает редактор (сохраняя правку).</summary>
    [RelayCommand]
    private void CloseEditor()
    {
        FlushPending();
        _editingId = null;
        IsEditing = false;
        EditorText = string.Empty;
        EditorTitle = string.Empty;
        IsDirty = false;
    }

    partial void OnEditorTextChanged(string value)
    {
        if (!IsEditing)
        {
            return;
        }

        IsDirty = true;
        EditorTitle = NotesLogic.DeriveTitle(value);

        if (AutosaveEnabled)
        {
            ScheduleAutosave();
        }
    }

    private System.Threading.Timer? _autosaveTimer;

    /// <summary>
    /// UI-диспетчер для записи из таймера. Автосохранение срабатывает в фоновом
    /// потоке, а ObservableCollection (список заметок) можно менять только в
    /// UI-потоке — иначе WinUI бросает исключение или тихо ломает биндинг.
    /// </summary>
    public Microsoft.UI.Dispatching.DispatcherQueue? DispatcherQueue { get; set; }

    private void ScheduleAutosave()
    {
        _autosaveTimer ??= new System.Threading.Timer(
            _ => FlushPendingForTimer(), null,
            System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

        _autosaveTimer.Change(AutosaveDelayMs, System.Threading.Timeout.Infinite);
    }

    private void FlushPendingForTimer()
    {
        try
        {
            // Сохранение на диск можно выполнять в фоне, а вот обновление
            // ObservableCollection — только в UI-потоке.
            var dispatcher = DispatcherQueue;
            if (dispatcher is not null && !dispatcher.HasThreadAccess)
            {
                dispatcher.TryEnqueue(() =>
                {
                    try
                    {
                        FlushPending();
                    }
                    catch (Exception)
                    {
                        // Ошибка уже отражена в SaveErrorText.
                    }
                });
                return;
            }

            FlushPending();
        }
        catch (Exception)
        {
            // Автосохранение не должно ронять приложение: ошибка уже в SaveErrorText.
        }
    }

    /// <summary>
    /// Записывает текущую правку немедленно (закрытие страницы/приложения,
    /// смена заметки). Текст из памяти не теряется даже при ошибке записи.
    /// </summary>
    public void FlushPending()
    {
        lock (_gate)
        {
            _autosaveTimer?.Change(
                System.Threading.Timeout.Infinite, System.Threading.Timeout.Infinite);

            if (!IsDirty || _editingId is null)
            {
                return;
            }

            var index = _all.FindIndex(n => n.Id == _editingId);
            if (index < 0)
            {
                return;
            }

            _all[index] = NotesLogic.Update(_all[index], EditorText, _clock());
            PersistNow();
            ApplyFilter();
        }
    }

    /// <summary>Запись на диск с честным статусом ошибки (данные в памяти сохраняются).</summary>
    private void PersistNow()
    {
        try
        {
            NotesStore.Save(_storePath, _all);
            IsDirty = false;
            SaveErrorText = string.Empty;
            StatusText = $"Заметок: {_all.Count}";
        }
        catch (Exception ex)
        {
            IsDirty = true;
            SaveErrorText = $"Не удалось сохранить: {ex.Message}. Текст остаётся в редакторе.";
            StatusText = SaveErrorText;
        }
    }

    private void ApplyFilter()
    {
        var filtered = NotesLogic.SortByUpdatedDescending(
            NotesLogic.Search(_all, SearchText));

        Notes.Clear();
        foreach (var note in filtered)
        {
            Notes.Add(new NoteListItem(note));
        }

        OnPropertyChanged(nameof(HasNoNotes));

        if (string.IsNullOrEmpty(SaveErrorText) && StatusText.Length == 0)
        {
            StatusText = SearchText.Length > 0
                ? $"Найдено: {filtered.Count} из {_all.Count}"
                : $"Заметок: {_all.Count}";
        }
    }
}
