using System;
using System.IO;
using System.Linq;
using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// CrashReportStore (Stage 8.3.2): запись отчётов, безопасность, ротация
/// последних 10, удаление ТОЛЬКО собственных crash-*.log.
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class CrashReportTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_crashreport_tests_" + Guid.NewGuid().ToString("N"));

    private string LogsDir => Path.Combine(_dir, "logs");

    public CrashReportTests() => Directory.CreateDirectory(_dir);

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

    // ================== Запись ==================

    [Fact]
    public void Write_creates_report_with_expected_content()
    {
        var path = CrashReportStore.Write(
            LogsDir, CrashReportKind.UnhandledXaml,
            "The thread tried to read from or write to a virtual address...",
            "at MonoDesktop.ShellWindow.ToggleFullScreen()",
            "0.1.0");

        Assert.NotNull(path);
        Assert.True(File.Exists(path));

        var content = File.ReadAllText(path!);
        Assert.Contains("Mono OS crash report", content);
        Assert.Contains("UnhandledXaml", content);
        Assert.Contains("0.1.0", content);
        Assert.Contains("ToggleFullScreen", content);
        Assert.True(Path.GetFileName(path).StartsWith("crash-"));
        Assert.EndsWith(".log", path);
    }

    [Fact]
    public void Write_creates_logs_directory_if_missing()
    {
        Assert.False(Directory.Exists(LogsDir));

        var path = CrashReportStore.Write(
            LogsDir, CrashReportKind.UnobservedTask, "msg", null, "0.1.0");

        Assert.NotNull(path);
        Assert.True(Directory.Exists(LogsDir));
    }

    [Fact]
    public void Write_never_throws_on_invalid_directory()
    {
        // Недопустимый путь (null-char) — метод обязан вернуть null, не бросать.
        var result = CrashReportStore.Write(
            "C:\\bad\0path", CrashReportKind.StartupRecovery, "m", "s", "v");

        Assert.Null(result);
    }

    [Fact]
    public void Write_returns_null_for_blank_directory()
    {
        Assert.Null(CrashReportStore.Write(
            "", CrashReportKind.UnhandledAppDomain, "m", "s", "v"));
    }

    [Fact]
    public void Two_reports_in_same_millisecond_get_distinct_names()
    {
        var first = CrashReportStore.Write(LogsDir, CrashReportKind.UnhandledXaml, "a", null, "v");
        var second = CrashReportStore.Write(LogsDir, CrashReportKind.UnhandledXaml, "b", null, "v");

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void Content_tolerates_missing_message_and_stack()
    {
        var content = CrashReportStore.BuildContent(
            CrashReportKind.UnhandledAppDomain, null, null, string.Empty);

        Assert.Contains("(empty)", content);
        Assert.Contains("(none)", content);
        Assert.Contains("unknown", content);
    }

    // ================== Ротация ==================

    private void CreateOwnReport(int index)
        // Имена строго нашего формата, лексикографический порядок = хронология.
        => File.WriteAllText(
            Path.Combine(LogsDir, $"crash-20261128-120000-{index:D3}.log"), "report");

    [Fact]
    public void Rotation_keeps_last_ten_own_reports()
    {
        Directory.CreateDirectory(LogsDir);
        for (var i = 0; i < 14; i++)
        {
            CreateOwnReport(i);
        }

        var deleted = CrashReportStore.RetainLatest(LogsDir);

        Assert.Equal(4, deleted);
        var remaining = CrashReportStore.ListOwnReports(LogsDir);
        Assert.Equal(CrashReportStore.MaxReports, remaining.Count);

        // Удалены самые старые, новейшие сохранены.
        Assert.False(File.Exists(Path.Combine(LogsDir, "crash-20261128-120000-001.log")));
        Assert.True(File.Exists(Path.Combine(LogsDir, "crash-20261128-120000-013.log")));
    }

    [Fact]
    public void Write_triggers_rotation_automatically()
    {
        Directory.CreateDirectory(LogsDir);
        for (var i = 0; i < 12; i++)
        {
            CreateOwnReport(i);
        }

        var path = CrashReportStore.Write(
            LogsDir, CrashReportKind.UnhandledXaml, "new", null, "v");

        Assert.NotNull(path);
        Assert.Equal(CrashReportStore.MaxReports,
            CrashReportStore.ListOwnReports(LogsDir).Count);
        Assert.True(File.Exists(path!)); // только что записанный не удалён
    }

    [Fact]
    public void Foreign_files_in_logs_directory_are_never_deleted()
    {
        Directory.CreateDirectory(LogsDir);
        for (var i = 0; i < 12; i++)
        {
            CreateOwnReport(i);
        }

        // Посторонние файлы: пользовательские данные и похожие, но НЕ наши имена.
        // ВАЖНО: NTFS регистронезависима — имена с другим timestamp, чтобы
        // не совпасть физически с созданными отчётами crash-...-NNN.log.
        var foreign = new[]
        {
            Path.Combine(LogsDir, "user-notes.txt"),
            Path.Combine(LogsDir, "crash-report-important.log"),    // не наш формат
            Path.Combine(LogsDir, "crash-2026.log"),                // не наш формат
            Path.Combine(LogsDir, "Crash-20261128-130000-001.log"), // другой регистр префикса
            Path.Combine(LogsDir, "backup.crash-20261128-130000-001.log"),
            Path.Combine(_dir, "outside.txt"),
        };
        foreach (var file in foreign)
        {
            File.WriteAllText(file, "keep me");
        }

        CrashReportStore.RetainLatest(LogsDir);

        foreach (var file in foreign)
        {
            Assert.True(File.Exists(file), $"Посторонний файл удалён: {file}");
        }
    }

    [Fact]
    public void ListOwnReports_returns_only_own_files_sorted()
    {
        Directory.CreateDirectory(LogsDir);
        CreateOwnReport(5);
        CreateOwnReport(2);
        File.WriteAllText(Path.Combine(LogsDir, "other.txt"), "x");

        var reports = CrashReportStore.ListOwnReports(LogsDir);

        Assert.Equal(2, reports.Count);
        Assert.Contains("120000-002", reports[0]);
        Assert.Contains("120000-005", reports[1]);
    }

    [Fact]
    public void Rotation_handles_missing_directory_silently()
        => Assert.Equal(0, CrashReportStore.RetainLatest(Path.Combine(_dir, "nope")));

    [Fact]
    public void Rotation_handles_empty_or_one_report()
    {
        Directory.CreateDirectory(LogsDir);
        Assert.Equal(0, CrashReportStore.RetainLatest(LogsDir));

        CreateOwnReport(1);
        Assert.Equal(0, CrashReportStore.RetainLatest(LogsDir));
        Assert.Single(CrashReportStore.ListOwnReports(LogsDir));
    }

    [Fact]
    public void Rotation_does_not_touch_anything_outside_logs_directory()
    {
        Directory.CreateDirectory(LogsDir);
        for (var i = 0; i < 12; i++)
        {
            CreateOwnReport(i);
        }

        var outside = Path.Combine(_dir, "crash-20261128-120000-000.log");
        File.WriteAllText(outside, "outside our directory");

        CrashReportStore.RetainLatest(LogsDir);

        Assert.True(File.Exists(outside)); // вне logs/ ничего не сканируется и не удаляется
    }
}
