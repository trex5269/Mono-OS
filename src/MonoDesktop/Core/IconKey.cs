using System;

namespace MonoDesktop.Core;

/// <summary>
/// ЕДИНОЕ правило ключа кэша иконок (Stage 12.1).
///
/// Первопричина дефекта «закрепления в Dock теряют иконку после перезапуска»:
/// запись шла по ключу <c>SHA256(lower(path))</c>, а чтение — по
/// <c>SHA256(path)</c> без нормализации. Для любого пути с заглавными буквами
/// (а это почти все реальные: <c>C:\Program Files\…</c>,
/// <c>…\Start Menu\…</c>) хеши не совпадали, файл иконки существовал на диске,
/// но никогда не находился.
///
/// Ключ обязан быть одинаковым на записи и на чтении, поэтому нормализация
/// собрана в одном месте и покрыта тестами. Регистр не значим: путь к exe в
/// Windows регистронезависим.
/// </summary>
public static class IconKey
{
    /// <summary>
    /// Нормализованный ключ: обрезанные пробелы + нижний регистр.
    /// Пустой/пробельный ключ недопустим — вызывающий обязан его отсеять.
    /// </summary>
    public static string Normalize(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return key.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// Ключ иконки по пути запуска (exe/.lnk) или по Id приложения.
    /// Одна и та же функция используется и при записи, и при чтении кэша.
    /// </summary>
    public static string ForPath(string path) => Normalize(path);

    /// <summary>Имя PNG-файла в кэше (SHA-256 нормализованного ключа).</summary>
    public static string FileName(string key) => MonoHash.Sha256Hex(Normalize(key)) + ".png";
}
