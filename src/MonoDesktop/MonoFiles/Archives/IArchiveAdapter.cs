using MonoDesktop.Core;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.Archives;

/// <summary>Запись внутри архива (готовые данные для списка).</summary>
public sealed record ArchiveEntryInfo(
    string EntryPath,       // путь внутри архива, «/»-разделитель
    string Name,
    bool IsFolder,
    long CompressedSize,
    long SizeBytes,
    DateTime Modified);

/// <summary>Итог извлечения: сколько извлечено и какие записи пропущены.</summary>
public sealed record ExtractResult(int ExtractedCount, IReadOnlyList<string> SkippedUnsafePaths);

/// <summary>
/// Адаптер одного семейства архивов. Реализации изолируют библиотеки
/// (встроенный .NET / SharpCompress) от остального кода.
/// </summary>
public interface IArchiveAdapter
{
    /// <summary>Поддержка чтения (всегда true у подключённых адаптеров).</summary>
    bool CanRead { get; }

    /// <summary>Поддерживает ли формат СОЗДАНИЕ архивов. RAR — false по лицензии.</summary>
    bool CanWrite { get; }

    /// <summary>Обрабатывает ли адаптер расширение (zip/7z/rar/tar/gz…).</summary>
    bool Handles(string extension);

    /// <summary>Содержимое архива.</summary>
    Task<IReadOnlyList<ArchiveEntryInfo>> ListAsync(string archivePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Извлечение всех или выбранных записей в targetDirectory
    /// (с защитой от Zip Slip; существующие файлы НЕ перезаписываются —
    /// конфликт решает колбэк).
    /// </summary>
    Task<ExtractResult> ExtractAsync(
        string archivePath,
        string targetDirectory,
        IReadOnlyList<string>? entriesToExtract,
        Func<ConflictInfo, Task<ConflictResponse?>>? askConflict,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default);

    /// <summary>Создание архива из файлов/папок (если CanWrite).</summary>
    Task CreateAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default);

    /// <summary>Добавление файлов в существующий архив (если поддерживается).</summary>
    bool CanAddToExisting => false;

    Task AddToArchiveAsync(
        string archivePath,
        IReadOnlyList<string> sourcePaths,
        IProgress<FileOperationProgress>? progress,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException(
            "Добавление в существующий архив этого формата не поддерживается.");
}
