using System;
using System.IO;
using System.Text.Json;

namespace MonoDesktop.Core;

/// <summary>Итог чтения версионного файла данных.</summary>
public enum VersionedFileStatus
{
    /// <summary>Данные прочитаны (текущая версия или легаси Stage 7 без конверта).</summary>
    Ok,

    /// <summary>Данные восстановлены из резерва .bak (основной был недоступен).</summary>
    FromBackup,

    /// <summary>Ни основного, ни резервного файла нет (штатный первый запуск).</summary>
    Missing,

    /// <summary>Файл есть, но недоступен (блокировка/ошибка доступа) — НЕ признак повреждения.</summary>
    Unavailable,

    /// <summary>Файл есть, но содержимое не разбирается как JSON ожидаемой формы.</summary>
    Corrupt,

    /// <summary>Файл будущей/неизвестной версии: не применяем, не перезаписываем (решение владельца).</summary>
    UnknownVersion,
}

/// <summary>Результат чтения версионного файла.</summary>
/// <param name="Value">Данные; null если Status ≠ Ok/FromBackup.</param>
/// <param name="Status">Как получены данные.</param>
public sealed record VersionedRead<T>(T? Value, VersionedFileStatus Status)
{
    /// <summary>Есть применимые данные (текущая версия или легаси).</summary>
    public bool HasData => Status is VersionedFileStatus.Ok or VersionedFileStatus.FromBackup;
}

/// <summary>
/// Версионные JSON-хранилища Mono (Stage 8.4.3): конверт {"v": 1, "data": …}
/// поверх AtomicFile. Легаси-файлы Stage 7 (без конверта) читаются как v1 —
/// данные пользователей не теряются при обновлении.
/// Правила: файл UnknownVersion не применяется и не перезаписывается
/// (решение владельца); Corrupt и Unavailable — разные статусы: заблокированный
/// файл никогда не объявляется повреждённым.
/// </summary>
public static class VersionedFile
{
    /// <summary>Текущая версия схем хранилищ.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, // конверт: "v", "data"
    };

    /// <summary>Атомарно пишет данные в конверте текущей версии.</summary>
    public static void Write<T>(string path, T data)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // Файл будущей версии не перезаписываем — храним для будущего апгрейда.
        var existing = AtomicFile.Read(path);
        if (existing.Status == DataFileStatus.Ok
            && existing.Bytes is not null
            && TryGetEnvelopeVersion(existing.Bytes, out var version)
            && version > CurrentVersion)
        {
            return;
        }

        var envelope = new VersionEnvelope<T>(CurrentVersion, data);
        AtomicFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(envelope, WriteOptions));
    }

    /// <summary>Читает конверт; легаси (без "v") принимается как текущая версия.</summary>
    public static VersionedRead<T> Read<T>(string path, JsonSerializerOptions? readOptions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var content = AtomicFile.ReadWithBackup(path);
        switch (content.Status)
        {
            case DataFileStatus.Missing:
                return new VersionedRead<T>(default, VersionedFileStatus.Missing);
            case DataFileStatus.Unavailable:
                return new VersionedRead<T>(default, VersionedFileStatus.Unavailable);
        }

        var parsed = Parse<T>(content.Bytes!, readOptions);
        return content.Status == DataFileStatus.FromBackup && parsed.Status == VersionedFileStatus.Ok
            ? new VersionedRead<T>(parsed.Value, VersionedFileStatus.FromBackup)
            : parsed;
    }

    /// <summary>Парсинг: конверт → легаси → Corrupt/UnknownVersion.</summary>
    private static VersionedRead<T> Parse<T>(byte[] bytes, JsonSerializerOptions? readOptions)
    {
        try
        {
            var root = JsonSerializer.Deserialize<JsonElement>(bytes, ReadOptions);

            // Конверт?
            if (root.ValueKind == JsonValueKind.Object
                && TryGetPropertyIgnoreCase(root, "v", out var vProperty)
                && vProperty.ValueKind == JsonValueKind.Number
                && vProperty.TryGetInt32(out var version))
            {
                if (version != CurrentVersion)
                {
                    return new VersionedRead<T>(default, VersionedFileStatus.UnknownVersion);
                }

                if (!TryGetPropertyIgnoreCase(root, "data", out var dataProperty))
                {
                    return new VersionedRead<T>(default, VersionedFileStatus.Corrupt);
                }

                var data = dataProperty.Deserialize<T>(readOptions ?? ReadOptions);
                return data is null
                    ? new VersionedRead<T>(default, VersionedFileStatus.Corrupt)
                    : new VersionedRead<T>(data, VersionedFileStatus.Ok);
            }

            // Не конверт (или форма неожиданная) — пробуем как легаси Stage 7.
            var legacy = JsonSerializer.Deserialize<T>(bytes, readOptions ?? ReadOptions);
            return legacy is null
                ? new VersionedRead<T>(default, VersionedFileStatus.Corrupt)
                : new VersionedRead<T>(legacy, VersionedFileStatus.Ok);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            return new VersionedRead<T>(default, VersionedFileStatus.Corrupt);
        }
    }

    /// <summary>Версия конверта из байтов; false — не конверт или не число.</summary>
    private static bool TryGetEnvelopeVersion(byte[] bytes, out int version)
    {
        version = 0;
        try
        {
            var root = JsonSerializer.Deserialize<JsonElement>(bytes, ReadOptions);
            if (root.ValueKind == JsonValueKind.Object
                && TryGetPropertyIgnoreCase(root, "v", out var vProperty)
                && vProperty.ValueKind == JsonValueKind.Number
                && vProperty.TryGetInt32(out var parsed))
            {
                version = parsed;
                return true;
            }
        }
        catch (Exception)
        {
            // Не конверт (легаси/битый) — правило не-перезаписи не применяется.
        }

        return false;
    }

    /// <summary>TryGetProperty у JsonElement чувствителен к регистру — ищем оба варианта.</summary>
    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement value)
    {
        if (obj.TryGetProperty(name, out value))
        {
            return true;
        }

        var upper = char.ToUpperInvariant(name[0]) + name[1..];
        return obj.TryGetProperty(upper, out value);
    }
}

/// <summary>Конверт версионного файла данных.</summary>
public sealed record VersionEnvelope<T>(int V, T Data);
