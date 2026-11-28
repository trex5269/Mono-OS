using System;
using System.Collections.Generic;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>
/// Заметка Mono Notes (Stage 9.3). Обычный класс (не record): XAML-компилятор
/// WinAppSDK 2.7 падает на records в DataTemplate.
/// Мутабельные поля + снимок: список в UI обновляется точечно.
/// </summary>
public sealed class NoteDto
{
    public NoteDto()
    {
    }

    public NoteDto(string id, string title, string body, string createdUtc, string updatedUtc)
    {
        Id = id;
        Title = title;
        Body = body;
        CreatedUtc = createdUtc;
        UpdatedUtc = updatedUtc;
    }

    public string Id { get; set; } = string.Empty;

    /// <summary>Заголовок (первая строка или «Без названия»).</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Текст заметки.</summary>
    public string Body { get; set; } = string.Empty;

    /// <summary>Создана (ISO 8601, UTC).</summary>
    public string CreatedUtc { get; set; } = string.Empty;

    /// <summary>Изменена (ISO 8601, UTC).</summary>
    public string UpdatedUtc { get; set; } = string.Empty;
}

/// <summary>
/// Чистая логика заметок (без UI и без диска): создание, правка, удаление,
/// поиск, сортировка, безопасная нормализация. Полностью тестируемая.
/// </summary>
public static class NotesLogic
{
    /// <summary>
    /// Строки тела. WinUI TextBox вставляет «\r» как перевод строки, файлы
    /// могут содержать «\r\n»/«\n» — поддерживаем все три варианта.
    /// </summary>
    public static string[] BodyLines(string? body)
        => (body ?? string.Empty)
            .Replace("\r\n", "\n")
            .Replace('\r', '\n')
            .Split('\n');

    /// <summary>Заголовок из тела: первая непустая строка, обрезанная до 60 символов.</summary>
    public static string DeriveTitle(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "Без названия";
        }

        var line = BodyLines(body)
            .Select(l => l.Trim())
            .FirstOrDefault(l => l.Length > 0);

        if (string.IsNullOrEmpty(line))
        {
            return "Без названия";
        }

        return line.Length <= 60 ? line : line[..60].TrimEnd() + "…";
    }

    /// <summary>Новая заметка с уникальным Id и текущим временем.</summary>
    public static NoteDto Create(string body, DateTime utcNow)
    {
        var stamp = utcNow.ToString("O");
        return new NoteDto(
            Guid.NewGuid().ToString("N"),
            DeriveTitle(body),
            body ?? string.Empty,
            stamp,
            stamp);
    }

    /// <summary>
    /// Применяет правку: тело + пересчитанный заголовок + метка времени.
    /// Id и CreatedUtc не меняются (история создания сохраняется).
    /// </summary>
    public static NoteDto Update(NoteDto note, string body, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(note);

        return new NoteDto(
            note.Id,
            DeriveTitle(body),
            body ?? string.Empty,
            note.CreatedUtc,
            utcNow.ToString("O"));
    }

    /// <summary>Удаление по Id; отсутствующий Id — без изменений.</summary>
    public static List<NoteDto> Remove(IReadOnlyList<NoteDto> notes, string id)
    {
        ArgumentNullException.ThrowIfNull(notes);
        return notes.Where(n => !string.Equals(n.Id, id, StringComparison.Ordinal)).ToList();
    }

    /// <summary>Поиск по заголовку и телу (без учёта регистра, пустой запрос — всё).</summary>
    public static List<NoteDto> Search(IReadOnlyList<NoteDto> notes, string? query)
    {
        ArgumentNullException.ThrowIfNull(notes);

        if (string.IsNullOrWhiteSpace(query))
        {
            return new List<NoteDto>(notes);
        }

        var needle = query.Trim();
        return notes
            .Where(n => Contains(n.Title, needle) || Contains(n.Body, needle))
            .ToList();
    }

    private static bool Contains(string? text, string needle)
        => text is not null && text.Contains(needle, StringComparison.OrdinalIgnoreCase);

    /// <summary>Сортировка по времени изменения: свежие сверху.</summary>
    public static List<NoteDto> SortByUpdatedDescending(IReadOnlyList<NoteDto> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);

        return notes
            .OrderByDescending(n => ParseUtc(n.UpdatedUtc))
            .ThenByDescending(n => n.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Нормализация прочитанных данных: убирает пустые Id/дубли, чинит
    /// заголовки и метки времени. Ничего не теряет: каждая заметка остаётся.
    /// </summary>
    public static List<NoteDto> Normalize(IReadOnlyList<NoteDto>? notes, DateTime utcNow)
    {
        if (notes is null || notes.Count == 0)
        {
            return new List<NoteDto>();
        }

        var stamp = utcNow.ToString("O");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<NoteDto>();

        foreach (var note in notes)
        {
            var id = string.IsNullOrWhiteSpace(note.Id) ? Guid.NewGuid().ToString("N") : note.Id;
            if (!seen.Add(id))
            {
                id = Guid.NewGuid().ToString("N"); // дубль Id — сохраняем обе заметки
                seen.Add(id);
            }

            var body = note.Body ?? string.Empty;
            result.Add(new NoteDto(
                id,
                string.IsNullOrWhiteSpace(note.Title) ? DeriveTitle(body) : note.Title,
                body,
                string.IsNullOrWhiteSpace(note.CreatedUtc) ? stamp : note.CreatedUtc,
                string.IsNullOrWhiteSpace(note.UpdatedUtc) ? stamp : note.UpdatedUtc));
        }

        return result;
    }

    /// <summary>Разбор метки времени: нечитаемая — минимальное время (в конец списка).</summary>
    private static DateTime ParseUtc(string? value)
        => DateTime.TryParse(value, null,
            System.Globalization.DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.ToUniversalTime()
            : DateTime.MinValue;
}

/// <summary>Хранилище заметок (Stage 9.3): атомарно, с .bak и защитой от потери.</summary>
public static class NotesStore
{
    /// <summary>
    /// Читает заметки. Возвращает статус чтения: вызывающий отличает
    /// «нет файла» от «повреждён/недоступен» и сообщает пользователю честно.
    /// </summary>
    public static (List<NoteDto> Notes, VersionedFileStatus Status) Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var read = VersionedFile.ReadRestoring<List<NoteDto>>(path);
        return (read.Value ?? new List<NoteDto>(), read.Status);
    }

    public static void Save(string path, IReadOnlyList<NoteDto> notes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(notes);
        VersionedFile.Write(path, notes);
    }
}
