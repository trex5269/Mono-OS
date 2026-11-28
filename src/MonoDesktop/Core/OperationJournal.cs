using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace MonoDesktop.Core;

/// <summary>Тип файловой операции Mono Files.</summary>
public enum FileOperationKind
{
    Copy,
    Move,
    Delete,
}

/// <summary>Статус файловой операции в журнале.</summary>
public enum FileOperationStatus
{
    /// <summary>Идёт сейчас (или была прервана сбоем/выключением — определить при старте).</summary>
    Running,

    /// <summary>Завершена успешно.</summary>
    Completed,

    /// <summary>Отменена пользователем.</summary>
    Cancelled,

    /// <summary>Завершилась ошибкой.</summary>
    Failed,

    /// <summary>Прервана (сбой/выключение) и уже показана пользователю при старте.</summary>
    Interrupted,
}

/// <summary>Запись журнала файловых операций (честный учёт незавершённых).</summary>
public sealed record OperationJournalEntry(
    string Id,                    // уникальный идентификатор (несколько одновременных операций)
    FileOperationKind Kind,
    IReadOnlyList<string> Sources,
    string Target,
    int ItemCount,
    string StartedUtc,
    FileOperationStatus Status,
    string? FinishedUtc);

/// <summary>
/// Журнал файловых операций Mono Files (Stage 8.4.5): записи Running при старте,
/// финализация при завершении. Пишется атомарно (AtomicFile) в версионном конверте.
/// Назначение — честный отчёт при следующем запуске: «операция была прервана»,
/// БЕЗ ложной гарантии сохранности и БЕЗ автоматических действий с файлами.
/// Ограничение: журнал сам может быть потерян при сбое — тогда отчёта не будет,
/// но данные (temp-copy + перенос источников после полного копирования) целы по построению.
/// </summary>
public static class OperationJournal
{
    /// <summary>Максимум записей в журнале (старые вытесняются).</summary>
    public const int MaxEntries = 50;

    /// <summary>Загружает журнал (пустой список — нет файла/битый/несовместимый).</summary>
    public static List<OperationJournalEntry> Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<List<OperationJournalEntry>>(path).Value
               ?? new List<OperationJournalEntry>();
    }

    /// <summary>Записывает начало операции. Возвращает уникальный идентификатор.</summary>
    public static string RecordStart(
        string path, FileOperationKind kind,
        IReadOnlyList<string> sources, string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var entry = new OperationJournalEntry(
            Id: Guid.NewGuid().ToString("N"),
            Kind: kind,
            Sources: sources,
            Target: target,
            ItemCount: sources.Count,
            StartedUtc: DateTime.UtcNow.ToString("O"),
            Status: FileOperationStatus.Running,
            FinishedUtc: null);

        var entries = Load(path);
        entries.Add(entry);
        Save(path, Trim(entries));

        return entry.Id;
    }

    /// <summary>Финализирует операцию (Completed/Cancelled/Failed).</summary>
    public static void RecordFinish(
        string path, string operationId, FileOperationStatus finalStatus)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (finalStatus == FileOperationStatus.Running)
        {
            throw new ArgumentException(
                "Финальный статус не может быть Running.", nameof(finalStatus));
        }

        var entries = Load(path);
        var index = entries.FindIndex(e => e.Id == operationId);
        if (index < 0)
        {
            return; // журнал потерян/переполнен — данные операций это не затрагивает
        }

        entries[index] = entries[index] with
        {
            Status = finalStatus,
            FinishedUtc = DateTime.UtcNow.ToString("O"),
        };
        Save(path, entries);
    }

    /// <summary>Незавершённые операции (Running) — кандидаты на «прервана сбоем/выключением».</summary>
    public static IReadOnlyList<OperationJournalEntry> FindInterrupted(
        IReadOnlyList<OperationJournalEntry> entries)
        => entries.Where(e => e.Status == FileOperationStatus.Running).ToList();

    /// <summary>Помечает показанные пользователю записи как Interrupted (сообщение не повторяется).</summary>
    public static void MarkInterruptedAsReported(string path, IReadOnlyList<string> operationIds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (operationIds.Count == 0)
        {
            return;
        }

        var entries = Load(path);
        var changed = false;
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Status == FileOperationStatus.Running
                && operationIds.Contains(entries[i].Id))
            {
                entries[i] = entries[i] with { Status = FileOperationStatus.Interrupted };
                changed = true;
            }
        }

        if (changed)
        {
            Save(path, entries);
        }
    }

    /// <summary>
    /// Подсчёт осиротевших temp-файлов копирования (.mono-copy-*) в папке.
    /// Только подсчёт: автоматическое удаление запрещено (решение владельца).
    /// </summary>
    public static int CountOrphanTempFiles(string directory)
    {
        try
        {
            if (!Directory.Exists(directory))
            {
                return 0;
            }

            return Directory.GetFiles(directory, "*mono-copy-*").Length;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Честный человекочитаемый отчёт о прерванных операциях (может быть пусто).</summary>
    public static string DescribeInterrupted(IReadOnlyList<OperationJournalEntry> interrupted)
    {
        if (interrupted.Count == 0)
        {
            return string.Empty;
        }

        var lines = new List<string>();
        foreach (var entry in interrupted)
        {
            lines.Add(DescribeOne(entry));
        }

        return "Предыдущий сеанс был прерван во время операции. " + string.Join(" ", lines)
               + " Данные могли скопироваться не полностью.";
    }

    private static string DescribeOne(OperationJournalEntry entry)
    {
        var kind = entry.Kind switch
        {
            FileOperationKind.Copy => "Копирование",
            FileOperationKind.Move => "Перемещение",
            FileOperationKind.Delete => "Удаление",
            _ => "Операция",
        };

        var place = entry.Kind == FileOperationKind.Delete
            ? $"(элементов: {entry.ItemCount})"
            : $"«{entry.Target}» (элементов: {entry.ItemCount})";

        return $"{kind} {place}";
    }

    private static List<OperationJournalEntry> Trim(List<OperationJournalEntry> entries)
        => entries.Count <= MaxEntries
            ? entries
            : entries.Skip(entries.Count - MaxEntries).ToList();

    private static void Save(string path, List<OperationJournalEntry> entries)
        => VersionedFile.Write(path, entries);
}
