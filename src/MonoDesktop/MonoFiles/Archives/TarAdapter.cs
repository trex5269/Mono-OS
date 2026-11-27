using System.Formats.Tar;
using System.IO.Compression;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Archives;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.Archives;

/// <summary>TAR и TAR.GZ (.tar/.tar.gz/.tgz) — встроенный System.Formats.Tar (MIT).</summary>
public sealed class TarAdapter : IArchiveAdapter
{
    public bool CanRead => true;
    public bool CanWrite => true;

    public bool Handles(string extension)
        => extension is ".tar" or ".gz" or ".tgz";

    public Task<IReadOnlyList<ArchiveEntryInfo>> ListAsync(string archivePath, CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<ArchiveEntryInfo>>(() =>
        {
            var result = new List<ArchiveEntryInfo>();

            using Stream stream = IsGZip(archivePath)
                ? new GZipStream(File.OpenRead(archivePath), CompressionMode.Decompress)
                : File.OpenRead(archivePath);

            using var reader = new TarReader(stream);
            TarEntry? entry;
            while ((entry = reader.GetNextEntry()) is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var isFolder = entry.EntryType == TarEntryType.Directory;
                result.Add(new ArchiveEntryInfo(
                    entry.Name.Replace('\\', '/'),
                    TrimToName(entry.Name),
                    isFolder,
                    entry.Length,
                    entry.Length,
                    entry.ModificationTime.DateTime));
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
        Directory.CreateDirectory(targetDirectory);

        await Task.Run(async () =>
        {
            using Stream stream = IsGZip(archivePath)
                ? new GZipStream(File.OpenRead(archivePath), CompressionMode.Decompress)
                : File.OpenRead(archivePath);

            using var reader = new TarReader(stream);
            TarEntry? entry;
            var extracted = 0;

            while ((entry = reader.GetNextEntry()) is not null)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var targetPath = SafePathValidator.GetSafeTargetPath(entry.Name, targetDirectory);
                if (targetPath is null)
                {
                    skipped.Add(entry.Name);
                    continue;
                }

                if (entry.EntryType == TarEntryType.Directory)
                {
                    Directory.CreateDirectory(targetPath);
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

                if (File.Exists(targetPath))
                {
                    var decision = askConflict is null
                        ? ConflictDecision.KeepBoth
                        : await ResolveAsync(askConflict, targetPath);
                    if (decision == ConflictDecision.Skip)
                    {
                        continue;
                    }
                }

                await entry.ExtractToFileAsync(targetPath, overwrite: false, cancellationToken);
                extracted++;
                progress?.Report(new FileOperationProgress(0, Path.GetFileName(targetPath), extracted, 0));
            }

            progress?.Report(new FileOperationProgress(100, string.Empty, extracted, extracted));
        }, cancellationToken);

        return new ExtractResult(0, skipped);
    }

    public Task CreateAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            var files = ZipAdapter_CollectFiles(sourcePaths);

            using Stream stream = File.Create(archivePath);
            Stream output = IsGZip(archivePath)
                ? new GZipStream(stream, CompressionLevel.Optimal)
                : stream;

            await using (output)
            {
                await using var tarWriter = new TarWriter(output);

                for (var i = 0; i < files.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var (path, relative) = files[i];

                    await tarWriter.WriteEntryAsync(path, relative.Replace('\\', '/'), cancellationToken);
                    progress?.Report(new FileOperationProgress(
                        (i + 1) * 100.0 / files.Count, Path.GetFileName(path), i + 1, files.Count));
                }
            }
        }, cancellationToken);

    // Вспомогательное

    private static bool IsGZip(string path)
        => path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
           || path.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase);

    private static string TrimToName(string path)
        => path.TrimEnd('/').Split('/').LastOrDefault() ?? path;

    private static async Task<ConflictDecision> ResolveAsync(
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict, string targetPath)
    {
        var response = await askConflict(new ConflictInfo(targetPath, 0, 0))
            ?? new ConflictResponse(ConflictDecision.Cancel, false);
        return response.Decision;
    }

    internal static List<(string Path, string Relative)> ZipAdapter_CollectFiles(IReadOnlyList<string> sources)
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
}
