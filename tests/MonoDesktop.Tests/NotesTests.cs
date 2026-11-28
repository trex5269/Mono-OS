using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.ViewModels;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>Mono Notes: логика заметок, хранилище, автосохранение (Stage 9.3).</summary>
public sealed class NotesTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono-notes-tests-" + Guid.NewGuid().ToString("N"));

    public NotesTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch
        {
            // Временная папка: неудачная очистка не влияет на результат.
        }
    }

    private string StorePath => Path.Combine(_dir, "notes.json");

    // ================== Логика ==================

    [Theory]
    [InlineData("", "Без названия")]
    [InlineData("   \n\t ", "Без названия")]
    [InlineData("Заголовок\nтекст", "Заголовок")]
    [InlineData("\n\n  Вторая строка\nдальше", "Вторая строка")]
    [InlineData("WinUI\rвторая строка", "WinUI")]        // \r как перевод строки (TextBox)
    [InlineData("CRLF\r\nвторая", "CRLF")]               // Windows-файл
    [InlineData("a\rb\nc", "a")]
    public void DeriveTitle_takes_first_nonempty_line(string body, string expected)
        => Assert.Equal(expected, NotesLogic.DeriveTitle(body));

    /// <summary>Все варианты перевода строки дают одинаковые строки тела.</summary>
    [Fact]
    public void BodyLines_handles_cr_lf_and_crlf()
    {
        Assert.Equal(new[] { "a", "b" }, NotesLogic.BodyLines("a\rb"));
        Assert.Equal(new[] { "a", "b" }, NotesLogic.BodyLines("a\r\nb"));
        Assert.Equal(new[] { "a", "b" }, NotesLogic.BodyLines("a\nb"));
    }

    [Fact]
    public void DeriveTitle_trims_long_lines()
    {
        var title = NotesLogic.DeriveTitle(new string('a', 100));
        Assert.Equal(61, title.Length); // 60 + «…»
        Assert.EndsWith("…", title);
    }

    [Fact]
    public void Create_generates_unique_ids_and_preserves_body()
    {
        var now = new DateTime(2026, 5, 4, 10, 0, 0, DateTimeKind.Utc);
        var a = NotesLogic.Create("Первый текст", now);
        var b = NotesLogic.Create("Первый текст", now);

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal("Первый текст", a.Body);
        Assert.Equal("Первый текст", a.Title);
        Assert.Equal(a.CreatedUtc, a.UpdatedUtc);
    }

    [Fact]
    public void Update_changes_body_and_time_but_keeps_id_and_created()
    {
        var created = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var note = NotesLogic.Create("Старый", created);

        var updated = NotesLogic.Update(note, "Новый заголовок\nтело", created.AddHours(2));

        Assert.Equal(note.Id, updated.Id);
        Assert.Equal(note.CreatedUtc, updated.CreatedUtc);
        Assert.Equal("Новый заголовок", updated.Title);
        Assert.Equal("Новый заголовок\nтело", updated.Body);
        Assert.NotEqual(updated.CreatedUtc, updated.UpdatedUtc);
    }

    [Fact]
    public void Remove_drops_only_requested_note()
    {
        var now = DateTime.UtcNow;
        var a = NotesLogic.Create("A", now);
        var b = NotesLogic.Create("B", now);

        var result = NotesLogic.Remove(new List<NoteDto> { a, b }, a.Id);

        Assert.Single(result);
        Assert.Equal(b.Id, result[0].Id);
    }

    [Fact]
    public void Remove_unknown_id_keeps_everything()
    {
        var notes = new List<NoteDto> { NotesLogic.Create("A", DateTime.UtcNow) };
        Assert.Single(NotesLogic.Remove(notes, "no-such-id"));
    }

    [Fact]
    public void Search_matches_title_and_body_case_insensitively()
    {
        var now = DateTime.UtcNow;
        var a = NotesLogic.Create("Купить молоко", now);
        var b = NotesLogic.Create("Список дел", now);
        b.Body = "Позвонить в банк";
        var notes = new List<NoteDto> { a, b };

        Assert.Single(NotesLogic.Search(notes, "МОЛОКО"));
        Assert.Single(NotesLogic.Search(notes, "банк"));
        Assert.Empty(NotesLogic.Search(notes, "нет-такого"));
        Assert.Equal(2, NotesLogic.Search(notes, "  ").Count);
    }

    [Fact]
    public void Sort_puts_most_recently_updated_first()
    {
        var baseTime = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        var old = NotesLogic.Create("Старая", baseTime);
        var fresh = NotesLogic.Create("Новая", baseTime.AddDays(1));

        var sorted = NotesLogic.SortByUpdatedDescending(new List<NoteDto> { old, fresh });

        Assert.Equal(fresh.Id, sorted[0].Id);
    }

    [Fact]
    public void Normalize_fixes_missing_fields_without_losing_notes()
    {
        var now = new DateTime(2026, 7, 7, 7, 7, 7, DateTimeKind.Utc);
        var broken = new List<NoteDto>
        {
            new() { Id = string.Empty, Title = string.Empty, Body = "Тело без заголовка" },
            new() { Id = "same", Title = "Первая", Body = "A" },
            new() { Id = "same", Title = "Вторая", Body = "B" },
        };

        var fixedNotes = NotesLogic.Normalize(broken, now);

        Assert.Equal(3, fixedNotes.Count);
        Assert.All(fixedNotes, n => Assert.False(string.IsNullOrWhiteSpace(n.Id)));
        Assert.All(fixedNotes, n => Assert.False(string.IsNullOrWhiteSpace(n.Title)));
        Assert.All(fixedNotes, n => Assert.False(string.IsNullOrWhiteSpace(n.UpdatedUtc)));
        Assert.Equal(3, fixedNotes.Select(n => n.Id).Distinct().Count());
        Assert.Equal("Тело без заголовка", fixedNotes[0].Title);
    }

    // ================== Хранилище ==================

    [Fact]
    public void Store_roundtrip_preserves_notes()
    {
        var notes = new List<NoteDto>
        {
            NotesLogic.Create("Первая заметка\nстрока", DateTime.UtcNow),
            NotesLogic.Create("Вторая", DateTime.UtcNow),
        };

        NotesStore.Save(StorePath, notes);
        var (loaded, status) = NotesStore.Load(StorePath);

        Assert.Equal(VersionedFileStatus.Ok, status);
        Assert.Equal(notes.Count, loaded.Count);
        Assert.Equal(notes[0].Body, loaded[0].Body);
    }

    [Fact]
    public void Store_load_missing_file_returns_empty()
    {
        var (notes, status) = NotesStore.Load(StorePath);

        Assert.Empty(notes);
        Assert.Equal(VersionedFileStatus.Missing, status);
    }

    [Fact]
    public void Store_recovers_from_backup_and_reports_it()
    {
        NotesStore.Save(StorePath, new List<NoteDto> { NotesLogic.Create("Живая", DateTime.UtcNow) });

        // Второй файл нужен, чтобы появился .bak (Replace создаёт его при перезаписи).
        NotesStore.Save(StorePath, new List<NoteDto> { NotesLogic.Create("Обновлённая", DateTime.UtcNow) });
        File.WriteAllText(StorePath, "{ битый json");

        var (notes, status) = NotesStore.Load(StorePath);

        Assert.Equal(VersionedFileStatus.FromBackup, status);
        Assert.Single(notes);
        Assert.True(File.Exists(StorePath + ".corrupt-") is false); // префикс имени .corrupt-<время>
        Assert.NotEmpty(Directory.GetFiles(_dir, "notes.json.corrupt-*"));
    }

    // ================== ViewModel: автосохранение и защита данных ==================

    private NotesViewModel CreateVm(DateTime? now = null)
        => new(StorePath, () => now ?? new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc))
        {
            AutosaveEnabled = false,
        };

    [Fact]
    public void Create_note_adds_it_and_opens_editor()
    {
        var vm = CreateVm();

        vm.CreateCommand.Execute(null);

        Assert.True(vm.IsEditing);
        Assert.Single(vm.Notes);
        Assert.Equal("Без названия", vm.Notes[0].Title);
        Assert.True(File.Exists(StorePath));
    }

    [Fact]
    public void Editing_updates_title_and_persists_after_flush()
    {
        var vm = CreateVm();
        vm.CreateCommand.Execute(null);

        vm.EditorText = "Список покупок\n- хлеб\n- молоко";
        Assert.True(vm.IsDirty);
        Assert.Equal("Список покупок", vm.EditorTitle);

        vm.FlushPending();

        Assert.False(vm.IsDirty);
        var (loaded, _) = NotesStore.Load(StorePath);
        Assert.Single(loaded);
        Assert.Equal("Список покупок\n- хлеб\n- молоко", loaded[0].Body);
    }

    [Fact]
    public void Edits_survive_vm_restart()
    {
        var vm = CreateVm();
        vm.CreateCommand.Execute(null);
        vm.EditorText = "Переживёт перезапуск";
        vm.FlushPending();

        var restarted = CreateVm();
        Assert.Single(restarted.Notes);
        Assert.Equal("Переживёт перезапуск", restarted.Notes[0].Note.Body);
    }

    [Fact]
    public void Delete_removes_note_from_disk()
    {
        var vm = CreateVm();
        vm.CreateCommand.Execute(null);
        vm.EditorText = "Удалить меня";
        vm.FlushPending();
        var item = vm.Notes[0];

        vm.DeleteCommand.Execute(item);

        Assert.Empty(vm.Notes);
        var (loaded, _) = NotesStore.Load(StorePath);
        Assert.Empty(loaded);
    }

    [Fact]
    public void Search_filters_list_but_keeps_all_notes()
    {
        var vm = CreateVm();
        vm.CreateCommand.Execute(null);
        vm.EditorText = "Купить молоко";
        vm.FlushPending();
        vm.CloseEditorCommand.Execute(null);

        vm.CreateCommand.Execute(null);
        vm.EditorText = "Позвонить в банк";
        vm.FlushPending();
        vm.CloseEditorCommand.Execute(null);

        vm.SearchText = "молоко";

        Assert.Single(vm.Notes);
        Assert.Equal("Купить молоко", vm.Notes[0].Title);

        vm.SearchText = string.Empty;
        Assert.Equal(2, vm.Notes.Count);
    }

    [Fact]
    public void Switching_notes_flushes_previous_edit()
    {
        var vm = CreateVm();
        vm.CreateCommand.Execute(null);
        vm.EditorText = "Первая правка";
        vm.FlushPending();
        vm.CloseEditorCommand.Execute(null);

        vm.CreateCommand.Execute(null);
        vm.EditorText = "Вторая правка";
        vm.FlushPending();
        vm.CloseEditorCommand.Execute(null);

        var (loaded, _) = NotesStore.Load(StorePath);
        Assert.Equal(2, loaded.Count);
        Assert.Contains(loaded, n => n.Body == "Первая правка");
        Assert.Contains(loaded, n => n.Body == "Вторая правка");
    }

    // ================== Защита от потери при ошибке записи ==================

    /// <summary>
    /// Ошибка записи НЕ теряет текст: он остаётся в редакторе, ошибка видна,
    /// IsDirty сохраняется, а файл на диске не портится.
    /// </summary>
    [Fact]
    public void Write_failure_keeps_text_and_reports_error()
    {
        var vm = CreateVm();
        vm.CreateCommand.Execute(null);
        vm.EditorText = "Важный текст";
        vm.FlushPending();

        // Захватываем файл монопольно — запись обязана провалиться.
        using (var hold = new FileStream(StorePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            vm.EditorText = "Важный текст, дополненный";
            vm.FlushPending();

            Assert.True(vm.IsDirty);
            Assert.NotEmpty(vm.SaveErrorText);
            Assert.Equal("Важный текст, дополненный", vm.EditorText);
        }

        // После освобождения файла повторная запись проходит и текст на диске.
        vm.FlushPending();
        Assert.False(vm.IsDirty);
        Assert.Empty(vm.SaveErrorText);

        var (loaded, _) = NotesStore.Load(StorePath);
        Assert.Equal("Важный текст, дополненный", loaded[0].Body);
    }

    /// <summary>Коррумпированный файл не теряется: сохраняется .corrupt-копия.</summary>
    [Fact]
    public void Corrupt_store_is_preserved_and_reported()
    {
        File.WriteAllText(StorePath, "не json вообще");
        var vm = CreateVm();

        Assert.Empty(vm.Notes);
        Assert.NotEqual(string.Empty, vm.StatusText);
        Assert.NotEmpty(Directory.GetFiles(_dir, "notes.json.corrupt-*"));
    }

    [Fact]
    public void NoteListItem_previews_body_without_title_line()
    {
        var note = new NoteDto("id", "Заголовок", "Заголовок\nвторая строка\nтретья", "", "");
        var item = new NoteListItem(note);

        Assert.Equal("вторая строка  третья", item.Preview);
    }

    /// <summary>Текст из WinUI TextBox (\r) даёт корректное превью, а не весь текст.</summary>
    [Fact]
    public void NoteListItem_previews_cr_separated_body()
    {
        var item = new NoteListItem(
            new NoteDto("id", "Заголовок", "Заголовок\rвторая строка", "", ""));

        Assert.Equal("вторая строка", item.Preview);
    }

    [Fact]
    public void NoteListItem_reports_empty_body()
    {
        var item = new NoteListItem(new NoteDto("id", "T", "T", "", ""));
        Assert.Equal("Пустая заметка", item.Preview);
    }
}
