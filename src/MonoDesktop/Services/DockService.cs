using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonoDesktop.Core;
using MonoDesktop.Platform;

namespace MonoDesktop.Services;

/// <summary>
/// Полоса дока: слияние закреплённых приложений и живых окон.
/// Хранилище закреплений — %LocalAppData%\MonoOS\pinned.json (Core/PinnedAppsStore).
/// Итоговый порядок/состояния строит Core/DockStripBuilder (чистая логика).
/// </summary>
public sealed class DockService
{
    // Единая точка путей данных Mono (Stage 8.4) — не конструируем пути вручную.
    private static readonly string StorePath = MonoDataPaths.Default.PinnedFile;

    private readonly IconCache _iconCache = new();

    /// <summary>
    /// Строит полосу: закрепления (из хранилища) + живые окна монитора.
    /// Встроенные приложения Mono не окна Win32 — их «запущенность» берётся
    /// из <see cref="MonoAppSession"/> (какие страницы открыты в оболочке).
    /// </summary>
    public async System.Threading.Tasks.Task<IReadOnlyList<DockItem>> BuildStripAsync(
        IReadOnlyList<WindowInfo> windows, long foregroundKey)
    {
        var pinned = LoadPinnedItems();
        return await System.Threading.Tasks.Task.Run(
            () => DockStripBuilder.Build(pinned, windows, foregroundKey, AppSession));
    }

    /// <summary>Сессия встроенных приложений (устанавливается при старте оболочки).</summary>
    public Core.MonoAppSession? AppSession { get; set; }

    /// <summary>Закрепить приложение (exe или .lnk путь запуска).</summary>
    public void Pin(string launchPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(launchPath);

        var pinned = LoadPinnedItems();
        var key = PinnedAppsStore.NormalizeKey(launchPath);

        if (pinned.Any(p => PinnedAppsStore.NormalizeKey(p.LaunchPath) == key))
        {
            return;
        }

        // Встроенное приложение Mono (Stage 9.2): имя из каталога, PNG нет —
        // чип UI нарисует глиф. IconKey хранит путь запуска (как у остальных).
        var monoApp = MonoAppCatalog.Find(launchPath);
        if (monoApp is not null)
        {
            pinned.Add(new PinnedItem(launchPath, monoApp.Name, string.Empty));
            Save(pinned);
            return;
        }

        var name = Path.GetFileNameWithoutExtension(launchPath);
        var iconPath = _iconCache.GetPathForExe(launchPath)
            ?? (IconCache.ExtractIconPngFromShell(launchPath) is { } png
                ? _iconCache.Save(png, launchPath)
                : string.Empty);

        pinned.Add(new PinnedItem(launchPath, name, iconPath));
        Save(pinned);
    }

    /// <summary>Открепить приложение.</summary>
    public void Unpin(string launchPath)
    {
        var key = PinnedAppsStore.NormalizeKey(launchPath);
        Save(LoadPinnedItems()
            .Where(p => PinnedAppsStore.NormalizeKey(p.LaunchPath) != key)
            .ToList());
    }

    private List<PinnedItem> LoadPinnedItems()
        => PinnedAppsStore.Load(StorePath)
            .Select(dto => new PinnedItem(
                dto.LaunchPath,
                dto.Name,
                _iconCache.TryGetPath(dto.IconKey) ?? string.Empty))
            .ToList();

    private void Save(IReadOnlyList<PinnedItem> items)
        => PinnedAppsStore.Save(StorePath, items
            .Select(p => new PinnedAppDto(p.LaunchPath, p.Name, p.LaunchPath))
            .ToList());
}
