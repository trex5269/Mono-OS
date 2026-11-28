using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// OperationJournal: честный учёт незавершённых файловых операций (Stage 8.4.5).
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class OperationJournalTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_journal_tests_" + Guid.NewGuid().ToString("N"));

    private string JournalPath => Path.Combine(_dir, "operations.json");

    public OperationJournalTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static IReadOnlyList<string> Some =>
        new[] { @"C:\Users\A\f1.txt", @"C:\Users\A\dir2" };

    [Fact]
    public void Record_start_writes_running_entry_with_unique_id()
    {
        var id1 = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\Target");
        var id2 = OperationJournal.RecordStart(JournalPath, FileOperationKind.Move, Some, @"C:\Target2");

        var entries = OperationJournal.Load(JournalPath);

        Assert.NotEqual(id1, id2); // несколько одновременных операций — уникальные ID
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.Equal(FileOperationStatus.Running, e.Status));
        Assert.Single(entries, e => e.Id == id1 && e.Kind == FileOperationKind.Copy);
        Assert.Single(entries, e => e.Id == id2 && e.Kind == FileOperationKind.Move);
    }

    [Fact]
    public void Record_finish_finalizes_status_and_keeps_history()
    {
        var id = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T");
        OperationJournal.RecordFinish(JournalPath, id, FileOperationStatus.Completed);

        var entry = Assert.Single(OperationJournal.Load(JournalPath));
        Assert.Equal(FileOperationStatus.Completed, entry.Status);
        Assert.NotNull(entry.FinishedUtc);
        Assert.Empty(OperationJournal.FindInterrupted(OperationJournal.Load(JournalPath)));
    }

    [Fact]
    public void All_final_statuses_are_distinguishable()
    {
        foreach (var status in new[] { FileOperationStatus.Completed, FileOperationStatus.Cancelled, FileOperationStatus.Failed })
        {
            var id = OperationJournal.RecordStart(JournalPath, FileOperationKind.Delete, Some, "");
            OperationJournal.RecordFinish(JournalPath, id, status);
        }

        var entries = OperationJournal.Load(JournalPath);
        Assert.Equal(3, entries.Count);
        Assert.Contains(FileOperationStatus.Completed, entries.Select(e => e.Status));
        Assert.Contains(FileOperationStatus.Cancelled, entries.Select(e => e.Status));
        Assert.Contains(FileOperationStatus.Failed, entries.Select(e => e.Status));
    }

    [Fact]
    public void FindInterrupted_reports_only_running()
    {
        var running = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T");
        var done = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T");
        OperationJournal.RecordFinish(JournalPath, done, FileOperationStatus.Completed);

        var interrupted = OperationJournal.FindInterrupted(OperationJournal.Load(JournalPath));

        var entry = Assert.Single(interrupted);
        Assert.Equal(running, entry.Id);
    }

    [Fact]
    public void MarkInterruptedAsReported_prevents_repeat_of_notice()
    {
        var id1 = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T1");
        OperationJournal.RecordStart(JournalPath, FileOperationKind.Move, Some, @"C:\T2");

        OperationJournal.MarkInterruptedAsReported(JournalPath, new[] { id1 });

        var interrupted = OperationJournal.FindInterrupted(OperationJournal.Load(JournalPath));
        var entry = Assert.Single(interrupted); // остался только второй
        Assert.NotEqual(id1, entry.Id);
    }

    [Fact]
    public void MarkInterrupted_never_touches_completed_entries()
    {
        var doneId = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T");
        OperationJournal.RecordFinish(JournalPath, doneId, FileOperationStatus.Completed);

        OperationJournal.MarkInterruptedAsReported(JournalPath, new[] { doneId });

        // Ничего не изменилось: Completed не переписывается в Interrupted.
        var entry = Assert.Single(OperationJournal.Load(JournalPath));
        Assert.Equal(FileOperationStatus.Completed, entry.Status);
    }

    [Fact]
    public void Journal_caps_history_to_max_entries()
    {
        for (var i = 0; i < OperationJournal.MaxEntries + 10; i++)
        {
            OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T");
        }

        Assert.Equal(OperationJournal.MaxEntries, OperationJournal.Load(JournalPath).Count);
    }

    [Fact]
    public void Honest_report_text_mentions_kind_target_and_unfinished_warning()
    {
        var id = OperationJournal.RecordStart(JournalPath, FileOperationKind.Move, Some, @"C:\TargetDir");
        var interrupted = OperationJournal.FindInterrupted(OperationJournal.Load(JournalPath));

        var text = OperationJournal.DescribeInterrupted(interrupted);

        Assert.Contains("прерван", text);
        Assert.Contains("Перемещение", text);
        Assert.Contains("C:\\TargetDir", text);
        Assert.Contains("не полностью", text); // ложной гарантии нет
    }

    [Fact]
    public void Delete_operation_report_shows_items_count_not_target()
    {
        OperationJournal.RecordStart(JournalPath, FileOperationKind.Delete, Some, target: "");
        var interrupted = OperationJournal.FindInterrupted(OperationJournal.Load(JournalPath));

        var text = OperationJournal.DescribeInterrupted(interrupted);

        Assert.Contains("Удаление", text);
        Assert.Contains("элементов: 2", text);
    }

    [Fact]
    public void Describe_with_no_interrupted_is_empty()
        => Assert.Equal(string.Empty,
            OperationJournal.DescribeInterrupted(OperationJournal.FindInterrupted(
                OperationJournal.Load(JournalPath))));

    [Fact]
    public void Orphan_temp_files_are_counted_not_deleted()
    {
        var targetDir = Path.Combine(_dir, "target");
        Directory.CreateDirectory(targetDir);
        File.WriteAllText(Path.Combine(_dir, "source-a.txt"), "s"); // источник — не сирота
        File.WriteAllText(Path.Combine(targetDir, "file.txt.mono-copy-1"), "partial");
        File.WriteAllText(Path.Combine(targetDir, "file.txt.mono-copy-2"), "partial");
        File.WriteAllText(Path.Combine(targetDir, "file.txt"), "done");

        Assert.Equal(2, OperationJournal.CountOrphanTempFiles(targetDir));

        // Ничего не удалено политикой (только подсчёт).
        Assert.Equal(3, Directory.GetFiles(targetDir).Length); // 2 сироты + завершённый файл
        Assert.True(File.Exists(Path.Combine(_dir, "source-a.txt")));
    }

    [Fact]
    public void Journal_file_is_versioned_and_survives_corruption_policy()
    {
        var id = OperationJournal.RecordStart(JournalPath, FileOperationKind.Copy, Some, @"C:\T");
        OperationJournal.RecordFinish(JournalPath, id, FileOperationStatus.Completed);

        // Файл журнала — версионный конверт поверх AtomicFile (8.4.2/8.4.3/8.4.4);
        // вторая запись (RecordFinish) создала .bak с предыдущей версией.
        var raw = File.ReadAllText(JournalPath);
        Assert.Contains("\"v\":", raw);
        Assert.True(File.Exists(JournalPath + ".bak"));
    }
}
