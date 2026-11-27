using MonoDesktop.Core;
using MonoDesktop.Services;
using MonoDesktop.MonoFiles.Archives;

namespace MonoDesktop.MonoFiles.Services;

/// <summary>
/// Фасад архиватора Mono Files: маршрутизация форматов к адаптерам.
/// Форматы: ZIP/TAR/GZ — встроенный .NET; RAR/7Z — SharpCompress (только чтение
/// для RAR: создание запрещено лицензией RARLAB).
/// </summary>
public sealed class ArchiveService
{
    private readonly List<IArchiveAdapter> _adapters;

    public ArchiveService(ZipAdapter zip, TarAdapter tar, SharpCompressAdapter rar, SharpCompressAdapter sevenZip)
    {
        _adapters =
        [
            zip,
            tar,
            rar,
            sevenZip,
        ];
    }

    /// <summary>Поддерживается ли формат для ЧТЕНИЯ.</summary>
    public bool CanRead(string extension)
        => FindAdapter(extension) is not null;

    /// <summary>Поддерживается ли формат для СОЗДАНИЯ. RAR — false по лицензии.</summary>
    public bool CanWrite(string extension)
        => FindAdapter(extension)?.CanWrite == true;

    /// <summary>Список поддерживаемых расширений чтения (для фильтров диалогов).</summary>
    public static IReadOnlyList<string> ReadableExtensions { get; }
        = [".zip", ".7z", ".rar", ".tar", ".gz", ".tgz"];

    private IArchiveAdapter? FindAdapter(string extension)
        => _adapters.FirstOrDefault(adapter => adapter.Handles(extension));

    private static string Extension(string path)
        => Path.GetExtension(path);

    public Task<IReadOnlyList<ArchiveEntryInfo>> ListAsync(string archivePath, CancellationToken cancellationToken = default)
    {
        var adapter = FindAdapter(Extension(archivePath))
            ?? throw new NotSupportedException($"Формат {Extension(archivePath)} не поддерживается.");
        return adapter.ListAsync(archivePath, cancellationToken);
    }

    public Task<ExtractResult> ExtractAsync(
        string archivePath,
        string targetDirectory,
        IReadOnlyList<string>? entriesToExtract,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var adapter = FindAdapter(Extension(archivePath))
            ?? throw new NotSupportedException($"Формат {Extension(archivePath)} не поддерживается.");
        return adapter.ExtractAsync(archivePath, targetDirectory,
            entriesToExtract, askConflict, progress, cancellationToken);
    }

    public Task CreateAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var adapter = FindAdapter(Extension(archivePath))
            ?? throw new NotSupportedException(
                $"Создание архивов .{Extension(archivePath)} не поддерживается. " +
                "RAR недоступен по лицензии RARLAB.");

        if (!adapter.CanWrite)
        {
            throw new NotSupportedException(
                "Создание RAR-архивов недоступно: формат защищён лицензией RARLAB.");
        }

        return adapter.CreateAsync(archivePath, sourcePaths, progress, cancellationToken);
    }

    /// <summary>Добавление файлов в существующий архив (если формат поддерживает).</summary>
    public Task AddToArchiveAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var adapter = FindAdapter(Extension(archivePath))
            ?? throw new NotSupportedException($"Формат {Extension(archivePath)} не поддерживается.");

        if (!adapter.CanAddToExisting)
        {
            throw new NotSupportedException(
                "Добавление в существующий архив этого формата не поддерживается " +
                "(создайте новый архив).");
        }

        return adapter.AddToArchiveAsync(archivePath, sourcePaths, progress, cancellationToken);
    }
}
