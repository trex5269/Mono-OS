using System;
using System.IO;
using System.Threading;

namespace MonoDesktop.Core;

/// <summary>Итог чтения файла данных: статус разделяет «нет файла», «недоступен» и успех.</summary>
public enum DataFileStatus
{
    /// <summary>Прочитан основной файл.</summary>
    Ok,

    /// <summary>Основной недоступен, прочитан резервный .bak.</summary>
    FromBackup,

    /// <summary>Ни основного, ни резервного файла нет (штатная ситуация первого запуска).</summary>
    Missing,

    /// <summary>Файл существует, но недоступен (блокировка/ошибка доступа). НЕ признак повреждения.</summary>
    Unavailable,
}

/// <summary>Содержимое файла данных + статус чтения.</summary>
/// <param name="Bytes">Данные; null для Missing/Unavailable.</param>
/// <param name="Status">Как получены данные.</param>
public sealed record DataFileContent(byte[]? Bytes, DataFileStatus Status)
{
    /// <summary>Есть валидные данные (основной или резерв).</summary>
    public bool HasData => Status is DataFileStatus.Ok or DataFileStatus.FromBackup;
}

/// <summary>
/// Атомарные файловые операции для хранилищ Mono (Stage 8.4.2). Байтовый уровень —
/// без знания о JSON; парсинг и политику повреждений решают вызывающие (8.4.3/8.4.4).
///
/// Запись: temp-файл в той же папке (FileOptions.WriteThrough + Flush(true) —
/// переживает отключение питания) → File.Replace с созданием .bak (предыдущая
/// валидная версия) либо File.Move при первой записи. Целевой файл никогда
/// не бывает полу-записанным: обрыв в любой момент оставляет на диске старый
/// файл (+ возможный temp-хвост, чистится при следующей записи).
///
/// Блокировки/ошибки записи: 3 повтора с паузами, затем IOException наверх —
/// файл остаётся в предыдущем валидном виде, вызывающий сохраняет состояние в памяти.
///
/// Ограничение (зафиксировано в PROJECT_NOTES): защита от конкурентной записи —
/// внутрипроцессная (статическая блокировка); межпроцессная появится вместе
/// с единственным экземпляром приложения (Stage 8.1).
/// </summary>
public static class AtomicFile
{
    private const string TempSuffix = ".mono-tmp";
    private const string BackupSuffix = ".bak";
    private const int MaxAttempts = 3;
    private const int RetryDelayMs = 120;

    // Внутрипроцессная сериализация записей (файлы настроек — редкие и маленькие).
    private static readonly object Gate = new();

    /// <summary>Атомарно записывает данные. При невозможности — IOException после 3 попыток.</summary>
    public static void Write(string path, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(bytes);

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        lock (Gate)
        {
            var temp = fullPath + TempSuffix;
            var backup = fullPath + BackupSuffix;

            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                try
                {
                    TryDeleteOrphan(temp);

                    // 1. Полная запись во временный файл с физическим сбросом на диск.
                    using (var stream = new FileStream(
                        temp, FileMode.Create, FileAccess.Write, FileShare.None,
                        bufferSize: 64 * 1024, FileOptions.WriteThrough))
                    {
                        stream.Write(bytes, 0, bytes.Length);
                        stream.Flush(flushToDisk: true);
                    }

                    // 2. Атомарная подмена: с резервом, если файл уже есть.
                    if (File.Exists(fullPath))
                    {
                        File.Replace(temp, fullPath, backup);
                    }
                    else
                    {
                        try
                        {
                            File.Move(temp, fullPath);
                        }
                        catch (IOException) when (File.Exists(fullPath))
                        {
                            // Файл появился между проверкой и Move — подменяем с резервом.
                            File.Replace(temp, fullPath, backup);
                        }
                    }

                    return;
                }
                catch (Exception ex) when (IsRetryable(ex))
                {
                    TryDeleteOrphan(temp);

                    if (attempt == MaxAttempts)
                    {
                        throw;
                    }

                    Thread.Sleep(RetryDelayMs * attempt);
                }
            }
        }
    }

    /// <summary>Читает основной файл. Missing — файла нет; Unavailable — заблокирован/ошибка доступа.</summary>
    public static DataFileContent Read(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            return new DataFileContent(null, DataFileStatus.Missing);
        }

        try
        {
            return new DataFileContent(File.ReadAllBytes(path), DataFileStatus.Ok);
        }
        catch (Exception ex) when (IsRetryable(ex))
        {
            return new DataFileContent(null, DataFileStatus.Unavailable);
        }
    }

    /// <summary>
    /// Читает основной файл, при его недоступности или отсутствии — резерв .bak
    /// (после переименования битого файла 8.4.4 основной может отсутствовать,
    /// а резерв оставаться). Unavailable возвращается только если нечитаемы ОБА файла.
    /// </summary>
    public static DataFileContent ReadWithBackup(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var main = Read(path);
        if (main.Status == DataFileStatus.Ok)
        {
            return main;
        }

        var backup = Read(path + BackupSuffix);
        if (backup.Status == DataFileStatus.Ok)
        {
            return new DataFileContent(backup.Bytes, DataFileStatus.FromBackup);
        }

        // Резерва нет/не читается — честный статус основного файла.
        return main;
    }

    /// <summary>Best-effort удаление temp-хвоста после обрыва (не бросает).</summary>
    public static void TryDeleteOrphan(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch (Exception)
        {
            // Осиротевший temp не критичен — будет удалён при следующей записи.
        }
    }

    /// <summary>Повторяемые ошибки: блокировки и проблемы доступа (не повреждение данных).</summary>
    private static bool IsRetryable(Exception ex)
        => ex is IOException or UnauthorizedAccessException;
}
