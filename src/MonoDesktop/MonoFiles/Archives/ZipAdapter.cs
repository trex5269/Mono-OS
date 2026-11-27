using System.IO.Compression;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Archives;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.Archives;

/// <summary>ZIP: чтение и создание на встроенном System.IO.Compression (MIT, .NET).</summary>
public sealed class ZipAdapter : IArchiveAdapter
{
    public bool CanRead => true;
    public bool CanWrite => true;
    public bool CanAddToExisting => true;

    public bool Handles(string extension)
        => extension.Equals(".zip", StringComparison.OrdinalIgnoreCase);

    public Task<IReadOnlyList<ArchiveEntryInfo>> ListAsync(string archivePath, CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<ArchiveEntryInfo>>(() =>
        {
            using var archive = ZipFile.OpenRead(archivePath);
            var result = new List<ArchiveEntryInfo>(archive.Entries.Count);

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith('/'))
                {
                    result.Add(new ArchiveEntryInfo(
                        entry.FullName, TrimSlash(entry.FullName), true,
                        entry.CompressedLength, entry.Length, entry.LastWriteTime.DateTime));
                }
                else
                {
                    result.Add(new ArchiveEntryInfo(
                        entry.FullName, entry.Name, false,
                        entry.CompressedLength, entry.Length, entry.LastWriteTime.DateTime));
                }
            }

            return result;
        }, cancellationToken);

    public async Task<ExtractResult> ExtractAsync(
        string archivePath,
        string targetDirectory,
        IReadOnlyList<string>? entriesToExtract,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        var skipped = new List<string>();
        var extracted = 0;
        Directory.CreateDirectory(targetDirectory);

        await Task.Run(async () =>
        {
            using var archive = ZipFile.OpenRead(archivePath);
            var selected = entriesToExtract is null
                ? archive.Entries
                : archive.Entries.Where(e => entriesToExtract.Contains(e.FullName));

            var entries = selected.ToList();
            var processed = 0L;

            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var relative = entry.FullName;
                if (string.IsNullOrEmpty(relative))
                {
                    continue;
                }

                // Zip Slip: небезопасные записи пропускаются и попадают в отчёт.
                var targetPath = SafePathValidator.GetSafeTargetPath(relative, targetDirectory);
                if (targetPath is null)
                {
                    skipped.Add(relative);
                    continue;
                }

                if (entry.FullName.EndsWith('/'))
                {
                    Directory.CreateDirectory(targetPath);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

                if (File.Exists(targetPath))
                {
                    var decision = await ResolveConflictAsync(
                        askConflict, targetPath, new FileInfo(targetPath).Length, entry.Length);
                    if (decision == ConflictDecision.Skip)
                    {
                        continue;
                    }
                }

                entry.ExtractToFile(targetPath, overwrite: true);
                extracted++;
                processed++;
                progress?.Report(new FileOperationProgress(
                    processed * 100.0 / entries.Count,
                    Path.GetFileName(targetPath), processed, entries.Count));
            }
        }, cancellationToken);

        return new ExtractResult(extracted, skipped);
    }

    public Task CreateAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            var files = CollectFiles(sourcePaths);
            var total = files.Count;

            using var stream = File.Create(archivePath);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);

            for (var i = 0; i < files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (path, relative) = files[i];
                archive.CreateEntryFromFile(path, relative.Replace('\\', '/'), CompressionLevel.Optimal);
                progress?.Report(new FileOperationProgress(
                    (i + 1) * 100.0 / total, Path.GetFileName(path), i + 1, total));
            }
        }, cancellationToken);

    public Task AddToArchiveAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
        => Task.Run(() =>
        {
            var files = CollectFiles(sourcePaths);
            var total = files.Count;

            using var stream = File.Open(archivePath, FileMode.Open, FileAccess.ReadWrite);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Update);

            for (var i = 0; i < files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (path, relative) = files[i];

                // Дубликаты перезаписываем (удалив старую запись с тем же именем).
                archive.GetEntry(relative.Replace('\\', '/'))?.Delete();
                archive.CreateEntryFromFile(path, relative.Replace('\\', '/'), CompressionLevel.Optimal);
                progress?.Report(new FileOperationProgress(
                    (i + 1) * 100.0 / total, Path.GetFileName(path), i + 1, total));
            }
        }, cancellationToken);

    // Вспомогательное

    public static string TrimSlash(string path)
        => path.TrimEnd('/').Split('/').LastOrDefault() ?? path;

    private static List<(string Path, string Relative)> CollectFiles(IReadOnlyList<string> sources)
    {
        var result = new List<(string, string)>();
        foreach (var source in sources)
        {
            var rootName = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));
            if (File.Exists(source))
            {
                result.Add((source, rootName));
                continue;
            }

            if (Directory.Exists(source))
            {
                foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
                {
                    result.Add((file, Path.Combine(rootName, Path.GetRelativePath(source, file))));
                }
            }
        }

        return result;
    }

    private static async Task<ConflictDecision> ResolveConflictAsync(
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        string targetPath, long existing, long incoming)
    {
        if (askConflict is null)
        {
            return ConflictDecision.KeepBoth;
        }

        var response = await askConflict(
            new ConflictInfo(targetPath, existing, incoming))
            ?? new ConflictResponse(ConflictDecision.Cancel, false);

        return response.Decision;
    }
}
