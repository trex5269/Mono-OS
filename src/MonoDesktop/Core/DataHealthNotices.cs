using System.Collections.Generic;
using System.IO;

namespace MonoDesktop.Core;

/// <summary>
/// Человекочитаемые уведомления о самовосстановлении хранилищ (Stage 8.4.4).
/// Чистое форматирование — тестируемое; показ — на странице Настроек.
/// </summary>
public static class DataHealthNotices
{
    /// <summary>Тексты обо всех самовосстановлениях текущего запуска (может быть пусто).</summary>
    public static IReadOnlyList<string> DescribeAll(IEnumerable<FileHealing> healings)
    {
        var notices = new List<string>();
        foreach (var healing in healings)
        {
            notices.Add(Describe(healing));
        }

        return notices;
    }

    /// <summary>Описание одного восстановления.</summary>
    public static string Describe(FileHealing healing)
    {
        var name = StoreName(healing.StorePath);
        var corruptName = Path.GetFileName(healing.CorruptFilePath);

        return healing.RestoredFromBackup
            ? $"{name} восстановлен(а) из резервной копии; повреждённая версия сохранена «{corruptName}»."
            : $"{name} повреждён(а) и восстановить не удалось; копия повреждённого файла сохранена «{corruptName}», используются значения по умолчанию.";
    }

    /// <summary>Дружелюбное имя хранилища по пути.</summary>
    public static string StoreName(string storePath)
        => Path.GetFileName(storePath) switch
        {
            "settings.json" => "Файл настроек",
            "pinned.json" => "Список закреплений дока",
            "appcatalog.json" => "Кэш каталога приложений",
            _ => $"Хранилище «{Path.GetFileName(storePath)}»",
        };
}
