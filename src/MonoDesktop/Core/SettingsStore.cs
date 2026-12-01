using System;
using System.Collections.Generic;
using System.Text.Json;

namespace MonoDesktop.Core;

/// <summary>DTO настроек Mono (JSON-конверт, Stage 8.4: {"v":1,"data":{…}}).</summary>
/// <param name="FilesStartFolder">Стартовая папка Mono Files.</param>
/// <param name="DockAutoHide">
/// Dock скрывается при работе с приложением (Stage 11.3). Параметр имеет
/// значение по умолчанию: файлы, записанные прежними версиями Mono, читаются
/// без миграции и получают автоскрытие включённым.
/// </param>
/// <param name="DockPosition">
/// Край экрана, к которому прикреплён Dock (Stage 13.1). Значение по
/// умолчанию — Bottom: файлы прежних версий читаются без миграции и дают
/// привычное нижнее положение.
/// </param>
/// <param name="DockMagnification">Увеличение иконок при наведении в процентах.</param>
public sealed record SettingsDto(
    string FilesStartFolder,
    bool DockAutoHide = true,
    DockPosition DockPosition = DockPosition.Bottom,
    double DockMagnification = SettingsDto.DefaultDockMagnification)
{
    public const double DefaultDockMagnification = 24;
}

/// <summary>
/// JSON-хранилище настроек Mono (%LocalAppData%\MonoOS\settings.json).
/// Чистая логика — тестируемая. Пишет через AtomicFile (атомарно, с .bak),
/// читает через VersionedFile (легаси Stage 7 без конверта принимается).
/// Тема хранится в реестре через ThemeService — здесь только остальное.
/// </summary>
public static class SettingsStore
{
    public static void Save(string path, SettingsDto settings)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);
        VersionedFile.Write(path, settings);
    }

    /// <returns>Настройки или null (нет файла/битый JSON).</returns>
    public static SettingsDto? Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<SettingsDto>(path).Value;
    }
}
