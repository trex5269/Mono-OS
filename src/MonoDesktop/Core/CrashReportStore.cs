using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace MonoDesktop.Core;

/// <summary>Вид аварийного события (Stage 8.3.2).</summary>
public enum CrashReportKind
{
    /// <summary>Необработанное исключение XAML/UI-потока.</summary>
    UnhandledXaml,

    /// <summary>Необработанное исключение AppDomain.</summary>
    UnhandledAppDomain,

    /// <summary>Ненаблюдённая ошибка задачи (TaskScheduler).</summary>
    UnobservedTask,

    /// <summary>Сбой в логике восстановления при старте.</summary>
    StartupRecovery,
}

/// <summary>
/// Отчёты о падениях Mono (Stage 8.3.2): запись в logs/crash-*.log,
/// хранение последних 10, удаление ИСКЛЮЧИТЕЛЬНО собственных файлов
/// строгого формата имени.
///
/// Безопасность:
/// - ни один метод не бросает наружу (диагностика не может ронять или
///   усугублять падение процесса);
/// - ротация удаляет только файлы, имя которых точно соответствует нашему
///   формату `crash-yyyyMMdd-HHmmss-fff[-N].log`; всё остальное в каталоге
///   (пользовательские файлы, чужие логи) не трогается;
/// - пользовательские данные и хранилища Mono не изменяются.
/// </summary>
public static class CrashReportStore
{
    /// <summary>Сколько последних отчётов хранить (решение владельца).</summary>
    public const int MaxReports = 10;

    private const string Prefix = "crash-";

    // Строгая проверка «своего» файла: crash-20261128-221500-123.log
    // или с суффиксом коллизии crash-20261128-221500-123-1.log.
    private static readonly Regex OwnFileName = new(
        @"^crash-\d{8}-\d{6}-\d{3}(-\d+)?\.log$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Пишет отчёт. Возвращает путь или null при любой ошибке (не бросает).
    /// После успешной записи применяет ротацию (хранится последние 10).
    /// </summary>
    public static string? Write(
        string logsDirectory,
        CrashReportKind kind,
        string? message,
        string? stackTrace,
        string appVersion)
    {
        if (string.IsNullOrWhiteSpace(logsDirectory))
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(logsDirectory);

            var path = BuildUniquePath(logsDirectory);
            File.WriteAllText(
                path,
                BuildContent(kind, message, stackTrace, appVersion),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            RetainLatest(logsDirectory);
            return path;
        }
        catch (Exception)
        {
            // Диагностика никогда не бросает: сбой записи не должен мешать
            // обработке самого падения.
            return null;
        }
    }

    /// <summary>
    /// Оставляет последние <paramref name="maxReports"/> СВОИХ отчётов.
    /// Посторонние файлы не удаляются. Возвращает число удалённых отчётов.
    /// </summary>
    public static int RetainLatest(string logsDirectory, int maxReports = MaxReports)
    {
        var limit = Math.Max(1, maxReports);

        try
        {
            if (!Directory.Exists(logsDirectory))
            {
                return 0;
            }

            var ownReports = Directory.GetFiles(logsDirectory)
                .Where(path => OwnFileName.IsMatch(Path.GetFileName(path)))
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal) // имя = хронология
                .ToList();

            var excess = ownReports.Count - limit;
            if (excess <= 0)
            {
                return 0;
            }

            var deleted = 0;
            foreach (var report in ownReports.Take(excess))
            {
                try
                {
                    File.Delete(report);
                    deleted++;
                }
                catch (Exception)
                {
                    // Один неудаляемый файл не мешает ротации остальных.
                }
            }

            return deleted;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Список собственных отчётов, от старых к новым (для диагностики/UI).</summary>
    public static IReadOnlyList<string> ListOwnReports(string logsDirectory)
    {
        try
        {
            if (!Directory.Exists(logsDirectory))
            {
                return Array.Empty<string>();
            }

            return Directory.GetFiles(logsDirectory)
                .Where(path => OwnFileName.IsMatch(Path.GetFileName(path)))
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal)
                .ToList();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Содержимое отчёта (чистое форматирование — тестируемое).</summary>
    public static string BuildContent(
        CrashReportKind kind,
        string? message,
        string? stackTrace,
        string appVersion)
    {
        var builder = new StringBuilder();
        builder.AppendLine("=== Mono OS crash report ===");
        builder.AppendLine("Time (local): " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        builder.AppendLine("Kind: " + kind);
        builder.AppendLine("App version: " + (string.IsNullOrWhiteSpace(appVersion) ? "unknown" : appVersion));

        try
        {
            builder.AppendLine("Process ID: " + Environment.ProcessId);
            builder.AppendLine("OS: " + Environment.OSVersion.VersionString);
        }
        catch (Exception)
        {
        }

        builder.AppendLine("--- message ---");
        builder.AppendLine(string.IsNullOrWhiteSpace(message) ? "(empty)" : message);
        builder.AppendLine("--- stack trace ---");
        builder.AppendLine(string.IsNullOrWhiteSpace(stackTrace) ? "(none)" : stackTrace);

        return builder.ToString();
    }

    private static string BuildUniquePath(string logsDirectory)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
        var candidate = Path.Combine(logsDirectory, $"{Prefix}{stamp}.log");

        for (var attempt = 1; File.Exists(candidate); attempt++)
        {
            candidate = Path.Combine(logsDirectory, $"{Prefix}{stamp}-{attempt}.log");
        }

        return candidate;
    }
}
