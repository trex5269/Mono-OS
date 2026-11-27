using System;

namespace MonoDesktop.MonoFiles.Models;

/// <summary>Элемент списка файлов — готовые к отображению данные (display model).</summary>
public sealed class FileSystemEntry
{
    public required string FullPath { get; init; }
    public required string Name { get; init; }
    public required bool IsFolder { get; init; }

    public long SizeBytes { get; init; }

    public DateTime Modified { get; init; }

    /// <summary>«Папка», «Изображение PNG», «Файл .xyz».</summary>
    public required string TypeDescription { get; init; }

    /// <summary>Готовый текст размера: «245 КБ» / «—» для папок.</summary>
    public required string SizeText { get; init; }

    /// <summary>Готовый текст даты: «27.11.2026 21:44».</summary>
    public required string ModifiedText { get; init; }

    /// <summary>Глиф Segoe MDL2 для иконки (папка/документ).</summary>
    public required string Glyph { get; init; }
}
