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

    /// <summary>
    /// Закрепить приложение (exe, .lnk или MSIX-путь запуска).
    /// </summary>
    /// <param name="launchPath">Путь запуска.</param>
    /// <param name="displayName">
    /// Готовое отображаемое имя из каталога приложений. Обязательно для MSIX:
    /// из <c>shell:AppsFolder\…!App</c> через Path.GetFileNameWithoutExtension
    /// получалось «Microsoft» (часть AUMID), и чип в Dock показывал бессмысленную
    /// подпись — вторая причина «закрепление потерялось/испортилось» (Stage 12.1).
    /// </param>
    /// <param name="iconKey">
    /// Ключ уже закэшированной иконки (PNG из каталога приложений). Для MSIX
    /// извлечь иконку по пути запуска нельзя — shell:-путь не файл.
    /// </param>
    public void Pin(string launchPath, string? displayName = null, string? iconKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(launchPath);

        var pinned = LoadPinnedItems();
        var key = PinnedAppsStore.NormalizeKey(launchPath);

        if (pinned.Any(p => PinnedAppsStore.NormalizeKey(p.LaunchPath) == key))
        {
            return;
        }

        // Встроенное приложение Mono (Stage 9.2): имя из каталога, PNG нет —
        // чип UI нарисует глиф.
        var monoApp = MonoAppCatalog.Find(launchPath);
        if (monoApp is not null)
        {
            pinned.Add(new PinnedItem(launchPath, monoApp.Name, string.Empty));
            Save(pinned);
            return;
        }

        var name = ResolveDisplayName(launchPath, displayName);
        var iconPath = ResolveIconPath(launchPath, iconKey);

        pinned.Add(new PinnedItem(launchPath, name, iconPath));
        Save(pinned);
    }

    /// <summary>Имя для чипа: явно переданное → из каталога → из пути (Core).</summary>
    private static string ResolveDisplayName(string launchPath, string? displayName)
        => LaunchPathInfo.DisplayName(launchPath, displayName);

    /// <summary>
    /// PNG-иконка: готовая из каталога → дисковый кэш по exe → извлечение
    /// оболочкой. Пустая строка — иконки нет (UI нарисует монограмму/глиф).
    /// </summary>
    private string ResolveIconPath(string launchPath, string? iconKey)
    {
        if (!string.IsNullOrWhiteSpace(iconKey))
        {
            var cached = _iconCache.TryGetPath(iconKey);
            if (cached is not null)
            {
                return cached;
            }
        }

        // MSIX-путь не файл: SHGetFileInfo по нему иконку не вернёт.
        if (!LaunchPathInfo.CanExtractIconFromPath(launchPath))
        {
            return string.Empty;
        }

        if (_iconCache.GetPathForExe(launchPath) is { } exeIcon)
        {
            return exeIcon;
        }

        return IconCache.ExtractIconPngFromShell(launchPath) is { } png
            ? _iconCache.Save(png, launchPath) ?? string.Empty
            : string.Empty;
    }

    /// <summary>Открепить приложение.</summary>
    public void Unpin(string launchPath)
    {
        var key = PinnedAppsStore.NormalizeKey(launchPath);
        Save(LoadPinnedItems()
            .Where(p => PinnedAppsStore.NormalizeKey(p.LaunchPath) != key)
            .ToList());
    }

    /// <summary>
    /// Приложение уже закреплено (Stage 13.6): нужно меню рабочего стола,
    /// чтобы показать «Закрепить» или «Открепить», но не оба сразу.
    /// </summary>
    public bool IsPinned(string launchPath)
    {
        if (string.IsNullOrWhiteSpace(launchPath))
        {
            return false;
        }

        var key = PinnedAppsStore.NormalizeKey(launchPath);
        return LoadPinnedItems()
            .Any(p => PinnedAppsStore.NormalizeKey(p.LaunchPath) == key);
    }

    private List<PinnedItem> LoadPinnedItems()
        => PinnedAppsStore.Load(StorePath)
            .Select(dto => new PinnedItem(
                dto.LaunchPath,
                dto.Name,
                // TryGetPath применяет то же правило ключа, что и запись (IconKey).
                _iconCache.TryGetPath(dto.IconKey) ?? string.Empty))
            .ToList();

    /// <summary>
    /// Сохранение закреплений. В поле IconKey пишется НОРМАЛИЗОВАННЫЙ ключ
    /// (не путь иконки): одинаковая нормализация на записи и чтении —
    /// единственное, что гарантирует находку иконки после перезапуска
    /// (Stage 12.1). Сам PNG-путь вычисляется из ключа при загрузке.
    /// </summary>
    private void Save(IReadOnlyList<PinnedItem> items)
        => PinnedAppsStore.Save(StorePath, items
            .Select(p => new PinnedAppDto(p.LaunchPath, p.Name, IconKey.ForPath(p.LaunchPath)))
            .ToList());
}
