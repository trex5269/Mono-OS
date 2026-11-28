using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Models;

namespace MonoDesktop.Services;

/// <summary>Прогресс файловой операции (UI-безопасен через IProgress).</summary>
public sealed record FileOperationProgress(
    double Percent, string CurrentItem, long ProcessedBytes, long TotalBytes);

/// <summary>Ответ пользователя на конфликт (диалог).</summary>
public sealed record ConflictResponse(ConflictDecision Decision, bool ApplyToAll);

/// <summary>Задаёт вопрос пользователю при конфликте. null — диалог отклонён.</summary>
public delegate Task<ConflictResponse?> ConflictCallback(ConflictInfo info);

/// <summary>
/// Файловые операции Mono Files: листинг дисков/папок, создание, переименование,
/// открытие. Все тяжёлые операции — асинхронно (Task.Run), UI не блокируется.
/// </summary>
public sealed class FileOperationsService
{
    /// <summary>Псевдопуть списка дисков (корень навигации).</summary>
    public const string DrivesRoot = "::{Drives}";

    // Журнал операций: честный отчёт о незавершённых при следующем запуске (Stage 8.4.5).
    private static readonly string OperationsPath = MonoDataPaths.Default.OperationsFile;

    /// <summary>Листинг дисков или содержимого папки. Недоступные элементы пропускаются.</summary>
    public Task<IReadOnlyList<FileSystemEntry>> ListDirectoryAsync(string path, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            if (path == DrivesRoot)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ListDrives();
            }

            var directory = new DirectoryInfo(path);
            var entries = new List<FileSystemEntry>();

            foreach (var item in directory.EnumerateFileSystemInfos())
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var isFolder = item is DirectoryInfo;
                    long size = 0;
                    if (item is FileInfo file)
                    {
                        size = file.Length;
                    }

                    entries.Add(new FileSystemEntry
                    {
                        FullPath = item.FullName,
                        Name = item.Name,
                        IsFolder = isFolder,
                        SizeBytes = size,
                        Modified = item.LastWriteTime,
                        TypeDescription = MonoPathFormatter.FormatFileType(item.Name, isFolder),
                        SizeText = isFolder ? "—" : MonoPathFormatter.FormatSize(size),
                        ModifiedText = MonoPathFormatter.FormatFileDateTime(item.LastWriteTime),
                        Glyph = isFolder ? "\uE8B7" : "\uE7C3",
                    });
                }
                catch
                {
                    // Недоступный элемент (права/лонг-путь) пропускаем, не роняя список.
                }
            }

            return (IReadOnlyList<FileSystemEntry>)entries
                .OrderByDescending(e => e.IsFolder)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }, cancellationToken);

    public Task CreateFolderAsync(string parentPath, string folderName, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            ValidateName(folderName);
            Directory.CreateDirectory(Path.Combine(parentPath, folderName));
        }, cancellationToken);

    public Task RenameAsync(string path, string newName, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            ValidateName(newName);

            var target = Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, newName);
            if (Directory.Exists(path))
            {
                Directory.Move(path, target);
            }
            else
            {
                File.Move(path, target);
            }
        }, cancellationToken);

    /// <summary>Открывает файл в стандартном приложении Windows. true — успешно.</summary>
    public async Task<bool> OpenFileWithDefaultAppAsync(string path)
    {
        try
        {
            var storageFile = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
            return await Windows.System.Launcher.LaunchFileAsync(storageFile);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[FileOperations] Open failed: {ex.Message}");
            return false;
        }
    }

    // ================== Статистика и поиск ==================

    /// <summary>Статистика элемента для окна свойств (папки считаются рекурсивно).</summary>
    public sealed record EntryStatistics(
        long TotalBytes, int FileCount, int FolderCount);

    /// <summary>Рекурсивная статистика папки/файла (UI-поток не занимает).</summary>
    public Task<EntryStatistics> GetStatisticsAsync(string path, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            long bytes = 0;
            var files = 0;
            var folders = 0;

            if (File.Exists(path))
            {
                files = 1;
                bytes = new FileInfo(path).Length;
                return new EntryStatistics(bytes, files, folders);
            }

            if (!Directory.Exists(path))
            {
                return new EntryStatistics(0, 0, 0);
            }

            folders = 1;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    files++;
                    bytes += new FileInfo(file).Length;
                }
                catch
                {
                    // недоступный файл пропускаем
                }
            }

            foreach (var directory in Directory.EnumerateDirectories(path))
            {
                folders++;
                _ = directory;
            }

            return new EntryStatistics(bytes, files, folders);
        }, cancellationToken);

    /// <summary>
    /// Рекурсивный поиск по имени с жёсткими лимитами (глубина ≤ 6, ≤ 200 результатов).
    /// Возвращает готовые элементы отображения.
    /// </summary>
    public Task<IReadOnlyList<FileSystemEntry>> SearchRecursiveAsync(
        string rootPath, string query, CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            const int maxResults = 200;
            const int maxDepth = 6;

            var results = new List<FileSystemEntry>();

            void Search(string directory, int depth)
            {
                if (results.Count >= maxResults || depth > maxDepth)
                {
                    return;
                }

                IEnumerable<FileSystemInfo> items;
                try
                {
                    items = new DirectoryInfo(directory).EnumerateFileSystemInfos();
                }
                catch
                {
                    return; // недоступная папка — пропускаем ветку
                }

                foreach (var item in items)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    try
                    {
                        var isFolder = item is DirectoryInfo;
                        if (MonoPathMatcher.Matches(item.Name, query))
                        {
                            long size = 0;
                            if (item is FileInfo file)
                            {
                                size = file.Length;
                            }

                            results.Add(new FileSystemEntry
                            {
                                FullPath = item.FullName,
                                Name = item.Name,
                                IsFolder = isFolder,
                                SizeBytes = size,
                                Modified = item.LastWriteTime,
                                TypeDescription = MonoPathFormatter.FormatFileType(item.Name, isFolder),
                                SizeText = isFolder ? "—" : MonoPathFormatter.FormatSize(size),
                                ModifiedText = MonoPathFormatter.FormatFileDateTime(item.LastWriteTime),
                                Glyph = isFolder ? "\uE8B7" : "\uE7C3",
                            });

                            if (results.Count >= maxResults)
                            {
                                return;
                            }
                        }

                        if (isFolder)
                        {
                            Search(item.FullName, depth + 1);
                        }
                    }
                    catch
                    {
                        // недоступный элемент — пропускаем
                    }
                }
            }

            Search(rootPath, depth: 1);
            return (IReadOnlyList<FileSystemEntry>)results;
        }, cancellationToken);

    // ================== Копирование / перемещение / удаление ==================

    /// <summary>
    /// Копирует файлы/папки в целевую папку: рекурсивно, с прогрессом,
    /// отменой и матрицей конфликтов (перезапись только по решению пользователя).
    /// </summary>
    public async Task CopyItemsAsync(
        IReadOnlyList<string> sources,
        string targetDirectory,
        ConflictPolicy policy,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        await CopyOrMoveAsync(sources, targetDirectory, move: false,
            policy, askConflict, progress, cancellationToken);
    }

    /// <summary>Перемещает файлы/папки (копирование + удаление источника).</summary>
    public async Task MoveItemsAsync(
        IReadOnlyList<string> sources,
        string targetDirectory,
        ConflictPolicy policy,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        await CopyOrMoveAsync(sources, targetDirectory, move: true,
            policy, askConflict, progress, cancellationToken);
    }

    /// <summary>Удаляет в Корзину (пакетно) или безвозвратно.</summary>
    public Task DeleteAsync(IReadOnlyList<string> paths, bool toRecycleBin, CancellationToken cancellationToken = default)
    {
        // Журнал: операция началась (Running) — при обрыве останется честная запись.
        var operationId = OperationJournal.RecordStart(
            OperationsPath, FileOperationKind.Delete, paths, target: string.Empty);

        return Task.Run(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (paths.Count == 0)
                {
                    OperationJournal.RecordFinish(
                        OperationsPath, operationId, FileOperationStatus.Completed);
                    return;
                }

                if (toRecycleBin)
                {
                    RecycleBin.Delete(paths);
                    OperationJournal.RecordFinish(
                        OperationsPath, operationId, FileOperationStatus.Completed);
                    return;
                }

                foreach (var path in paths)
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, recursive: true);
                    }
                    else if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }

                OperationJournal.RecordFinish(
                    OperationsPath, operationId, FileOperationStatus.Completed);
            }
            catch (OperationCanceledException)
            {
                OperationJournal.RecordFinish(
                    OperationsPath, operationId, FileOperationStatus.Cancelled);
                throw;
            }
            catch (Exception)
            {
                OperationJournal.RecordFinish(
                    OperationsPath, operationId, FileOperationStatus.Failed);
                throw;
            }
        }, cancellationToken);
    }

    private async Task CopyOrMoveAsync(
        IReadOnlyList<string> sources,
        string targetDirectory,
        bool move,
        ConflictPolicy policy,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        // Журнал: операция началась (Running) — при обрыве останется честная запись.
        var operationId = OperationJournal.RecordStart(
            OperationsPath,
            move ? FileOperationKind.Move : FileOperationKind.Copy,
            sources,
            targetDirectory);

        try
        {
            await CopyOrMoveCoreAsync(sources, targetDirectory, move,
                policy, askConflict, progress, cancellationToken);
            OperationJournal.RecordFinish(
                OperationsPath, operationId, FileOperationStatus.Completed);
        }
        catch (OperationCanceledException)
        {
            OperationJournal.RecordFinish(
                OperationsPath, operationId, FileOperationStatus.Cancelled);
            throw;
        }
        catch (Exception)
        {
            OperationJournal.RecordFinish(
                OperationsPath, operationId, FileOperationStatus.Failed);
            throw;
        }
    }

    private async Task CopyOrMoveCoreAsync(
        IReadOnlyList<string> sources,
        string targetDirectory,
        bool move,
        ConflictPolicy policy,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        ValidateTransfer(sources, targetDirectory);
        Directory.CreateDirectory(targetDirectory);

        // 1. Собираем план: файл → относительный путь + размер.
        var plan = new List<(string Source, string RelativePath, long Bytes)>();
        foreach (var source in sources)
        {
            if (File.Exists(source))
            {
                plan.Add((source, Path.GetFileName(source), new FileInfo(source).Length));
            }
            else if (Directory.Exists(source))
            {
                var rootName = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));
                foreach (var file in Directory.EnumerateFiles(
                    source, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.Combine(rootName,
                        Path.GetRelativePath(source, file));
                    plan.Add((file, relative, new FileInfo(file).Length));
                }
            }
        }

        var totalBytes = plan.Sum(p => p.Bytes);
        long processedBytes = 0;
        var currentPolicy = policy;
        var moveIncomplete = false;
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        // 2. Копирование с конфликтами и прогрессом.
        foreach (var (source, relativePath, bytes) in plan)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var target = Path.Combine(targetDirectory, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);

            if (File.Exists(target))
            {
                var decision = ConflictResolver.Decide(currentPolicy,
                    new ConflictInfo(target, new FileInfo(target).Length, bytes));

                if (decision is null)
                {
                    var response = askConflict is not null
                        ? await askConflict(
                            new ConflictInfo(target, new FileInfo(target).Length, bytes))
                        : null;

                    response ??= new ConflictResponse(ConflictDecision.Cancel, false);

                    decision = response.Decision;
                    currentPolicy = ConflictResolver.Apply(
                        currentPolicy, response.Decision, response.ApplyToAll);
                }

                switch (decision)
                {
                    case ConflictDecision.Cancel:
                        linkedCts.Cancel();
                        throw new OperationCanceledException(cancellationToken);
                    case ConflictDecision.Skip:
                        moveIncomplete = move;
                        continue;
                    case ConflictDecision.KeepBoth:
                        target = UniquePath(target);
                        break;
                }

                cancellationToken.ThrowIfCancellationRequested();
            }

            var fileName = Path.GetFileName(target);
            progress?.Report(new FileOperationProgress(
                totalBytes == 0 ? 100 : processedBytes * 100.0 / totalBytes,
                fileName, processedBytes, totalBytes));

            await CopyFileAsync(source, target, bytes, processedBytes,
                totalBytes, progress, linkedCts.Token);
            processedBytes += bytes;

        }

        if (move && !moveIncomplete)
        {
            // Remove sources only after every planned file copied successfully.
            foreach (var source in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Directory.Exists(source))
                {
                    Directory.Delete(source, recursive: true);
                }
                else if (File.Exists(source))
                {
                    File.Delete(source);
                }
            }
        }

        progress?.Report(new FileOperationProgress(100, string.Empty, totalBytes, totalBytes));
    }

    private static async Task CopyFileAsync(
        string source, string target, long bytes,
        long processedBytes, long totalBytes,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        var temporaryTarget = target + ".mono-copy-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true))
            await using (var output = new FileStream(temporaryTarget, FileMode.CreateNew, FileAccess.Write, FileShare.None, 64 * 1024, useAsync: true))
            {
                var buffer = new byte[1024 * 1024];
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    processedBytes += read;
                    progress?.Report(new FileOperationProgress(
                        totalBytes == 0 ? 100 : processedBytes * 100.0 / totalBytes,
                        Path.GetFileName(target), processedBytes, totalBytes));
                }

                await output.FlushAsync(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryTarget, target, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryTarget))
                {
                    File.Delete(temporaryTarget);
                }
            }
            catch
            {
                // Best-effort cleanup; the source and destination remain intact.
            }
        }
    }

    private static void ValidateTransfer(IReadOnlyList<string> sources, string targetDirectory)
    {
        var target = Path.GetFullPath(targetDirectory)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;

        foreach (var source in sources)
        {
            var fullSource = Path.GetFullPath(source)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(fullSource, target.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                || target.StartsWith(fullSource + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("Нельзя копировать или перемещать папку в саму себя или её подпапку.");
            }
        }
    }

    private static string UniquePath(string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            var candidate = ConflictResolver.BuildKeepBothPath(path, attempt);
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("Недопустимое имя файла или папки.", nameof(name));
        }
    }

    // ================== Корзина (SHFileOperation, FOF_ALLOWUNDO) ==================

    private static class RecycleBin
    {
        private const int FO_DELETE = 3;
        private const ushort FOF_ALLOWUNDO = 0x40;
        private const ushort FOF_NOCONFIRMATION = 0x10;
        private const ushort FOF_SILENT = 0x4;
        private const ushort FOF_NOERRORUI = 0x400;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public IntPtr pFrom;
            public IntPtr pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public IntPtr lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT operation);

        /// <summary>Пакетное удаление в Корзину Windows.</summary>
        public static void Delete(IReadOnlyList<string> paths)
        {
            var from = string.Join('\0', paths) + "\0\0";
            var pFrom = Marshal.StringToCoTaskMemUni(from);
            try
            {
                var operation = new SHFILEOPSTRUCT
                {
                    wFunc = FO_DELETE,
                    pFrom = pFrom,
                    fFlags = (ushort)(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI),
                };

                var result = SHFileOperation(ref operation);
                if (result != 0)
                {
                    throw new IOException($"Не удалось удалить в Корзину (код {result}).");
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(pFrom);
            }
        }
    }

    private static IReadOnlyList<FileSystemEntry> ListDrives()
        => DriveInfo.GetDrives()
            .Where(drive => drive.IsReady)
            .Select(drive =>
            {
                var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                    ? drive.Name
                    : $"{drive.VolumeLabel} ({drive.Name})";
                var type = drive.DriveType switch
                {
                    DriveType.Fixed => "Локальный диск",
                    DriveType.Removable => "Съёмный диск",
                    DriveType.Network => "Сетевой диск",
                    DriveType.CDRom => "Оптический диск",
                    _ => "Диск",
                };
                return new FileSystemEntry
                {
                    FullPath = drive.Name,
                    Name = label,
                    IsFolder = true,
                    Modified = default,
                    TypeDescription = type,
                    SizeText = "—",
                    ModifiedText = string.Empty,
                    Glyph = "\uE8B7",
                };
            })
            .OrderBy(drive => drive.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
