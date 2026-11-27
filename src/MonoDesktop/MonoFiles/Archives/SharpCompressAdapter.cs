using SharpCompress.Archives;
using SharpCompress.Archives.Rar;
using SharpCompress.Archives.SevenZip;
using SharpCompress.Common;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Archives;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.Archives;

/// <summary>
/// RAR и 7Z: чтение/извлечение через SharpCompress 1.0 (MIT, управляемый код).
/// СОЗДАНИЕ: RAR — НЕВОЗМОЖНО по лицензии RARLAB; 7Z — отложено
/// (API писателя SharpCompress 1.0 нестабилен), появится в следующей итерации.
/// </summary>
public sealed class SharpCompressAdapter : IArchiveAdapter
{
    private readonly bool _isRar;

    private SharpCompressAdapter(bool isRar) => _isRar = isRar;

    public static SharpCompressAdapter Rar { get; } = new(isRar: true);
    public static SharpCompressAdapter SevenZip { get; } = new(isRar: false);

    public bool CanRead => true;

    public bool CanWrite => false;

    public bool Handles(string extension)
        => _isRar
            ? extension.Equals(".rar", StringComparison.OrdinalIgnoreCase)
            : extension.Equals(".7z", StringComparison.OrdinalIgnoreCase);

    public Task<IReadOnlyList<ArchiveEntryInfo>> ListAsync(string archivePath, CancellationToken cancellationToken = default)
        => Task.Run<IReadOnlyList<ArchiveEntryInfo>>(() =>
        {
            using var archive = OpenArchive(archivePath);
            var result = new List<ArchiveEntryInfo>();

            foreach (var entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var key = entry.Key ?? string.Empty;
                if (entry.IsDirectory)
                {
                    result.Add(new ArchiveEntryInfo(
                        key, TrimToName(key), true,
                        entry.CompressedSize, entry.Size,
                        entry.LastModifiedTime ?? default));
                    continue;
                }

                result.Add(new ArchiveEntryInfo(
                    key, Path.GetFileName(key), false,
                    entry.CompressedSize, entry.Size,
                    entry.LastModifiedTime ?? default));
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

        using var archive = OpenArchive(archivePath);
        var entries = archive.Entries.ToList();
        var index = 0;

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var key = entry.Key ?? string.Empty;
            var targetPath = SafePathValidator.GetSafeTargetPath(key, targetDirectory);
            if (targetPath is null)
            {
                skipped.Add(key);
                continue;
            }

            if (entry.IsDirectory)
            {
                Directory.CreateDirectory(targetPath);
                continue;
            }

            if (entriesToExtract is not null && !entriesToExtract.Contains(key))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

            if (File.Exists(targetPath))
            {
                var response = askConflict is not null
                    ? await askConflict(new ConflictInfo(
                        targetPath, new FileInfo(targetPath).Length, entry.Size))
                    : null;

                response ??= new ConflictResponse(ConflictDecision.Cancel, false);

                if (response.Decision != ConflictDecision.Overwrite
                    && response.Decision != ConflictDecision.KeepBoth)
                {
                    continue;
                }

                if (response.Decision == ConflictDecision.KeepBoth)
                {
                    targetPath = UniquePath(targetPath);
                }
            }

            entry.WriteToFile(targetPath, new ExtractionOptions
            {
                Overwrite = true,
                ExtractFullPath = false,
            });
            extracted++;

            index++;
            progress?.Report(new FileOperationProgress(
                index * 100.0 / entries.Count, Path.GetFileName(targetPath), index, entries.Count));
        }

        return new ExtractResult(extracted, skipped);
    }

    public Task CreateAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
        => Task.FromException(new NotSupportedException(
            "Создание RAR-архивов недоступно по лицензии RARLAB; " +
            "создание 7Z появится в следующем обновлении Mono Files."));

    // Вспомогательное

    private IArchive OpenArchive(string archivePath)
        => _isRar
            ? RarArchive.Open(archivePath)
            : SevenZipArchive.Open(archivePath);

    private static string TrimToName(string path)
        => path.TrimEnd('/').Split('/').LastOrDefault() ?? path;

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
}
