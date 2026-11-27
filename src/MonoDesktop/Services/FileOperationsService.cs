using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonoDesktop.Core;
using MonoDesktop.MonoFiles.Models;

namespace MonoDesktop.Services;

/// <summary>
/// Файловые операции Mono Files: листинг дисков/папок, создание, переименование,
/// открытие. Все тяжёлые операции — асинхронно (Task.Run), UI не блокируется.
/// </summary>
public sealed class FileOperationsService
{
    /// <summary>Псевдопуть списка дисков (корень навигации).</summary>
    public const string DrivesRoot = "::{Drives}";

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

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("Недопустимое имя файла или папки.", nameof(name));
        }
    }
}
