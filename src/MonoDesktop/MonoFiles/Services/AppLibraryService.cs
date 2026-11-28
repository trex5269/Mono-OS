using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CommunityToolkit.Mvvm.Messaging;
using MonoDesktop.Core;
using MonoDesktop.Platform;

namespace MonoDesktop.MonoFiles.Services;

/// <summary>Приложение из библиотеки Mono (готовые данные для лаунчера).
/// Обычный класс (не record): XAML-компилятор WinUI падает на x:Bind по records.</summary>
public sealed class AppEntry
{
    public AppEntry(string id, string name, string kind, string iconPath, string glyph = "")
    {
        Id = id;
        Name = name;
        Kind = kind;
        IconPath = iconPath;
        Glyph = glyph;
    }

    public string Id { get; }
    public string Name { get; }
    public string Kind { get; }

    /// <summary>Путь к PNG в кэше иконок; пустая строка — иконки нет.</summary>
    public string IconPath { get; }

    /// <summary>Глиф Segoe MDL2 Assets для встроенных приложений Mono (пусто — нет).</summary>
    public string Glyph { get; }

    /// <summary>true — иконка есть (иначе UI рисует глиф или моно-чип с буквой).</summary>
    public bool HasIcon => !string.IsNullOrEmpty(IconPath);

    /// <summary>Первая буква имени для fallback-чипа без иконки.</summary>
    public string Initial
        => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();
}

/// <summary>
/// Библиотека приложений: обнаружение (MSIX + Start Menu), кэш каталога
/// (JSON) и кэш иконок (PNG). Полное обновление — по требованию.
/// </summary>
public sealed class AppLibraryService
{
    private readonly IconCache _iconCache = new();
    private List<AppEntry> _catalog = new();

    /// <summary>Полный каталог (отсортирован по имени, без дублей).</summary>
    public IReadOnlyList<AppEntry> Catalog => _catalog;

    /// <summary>
    /// Загружает библиотеку: кэш (если есть и не форсим) → иначе полное
    /// обнаружение. Список готов для UI. Встроенные приложения Mono
    /// (Stage 9.2) всегда идут первыми — они не зависят от диска.
    /// </summary>
    public async System.Threading.Tasks.Task<IReadOnlyList<AppEntry>> GetCatalogAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && _catalog.Count > 0)
        {
            return _catalog;
        }

        var cachePath = GetCachePath();

        if (!forceRefresh)
        {
            var cached = AppCatalogCache.Load(cachePath);
            if (cached is not null)
            {
                _catalog = MergeBuiltIn(cached
                    .Select(dto => new AppEntry(dto.Id, dto.Name, dto.Kind, dto.IconPath ?? string.Empty)));
                return _catalog;
            }
        }

        var discovered = await AppDiscovery.DiscoverAsync();

        var dtos = new List<AppCatalogDto>();
        foreach (var app in discovered)
        {
            string? iconPath = null;
            if (app.IconPng is { Length: > 0 })
            {
                iconPath = _iconCache.Save(app.IconPng, app.Id);
            }

            dtos.Add(new AppCatalogDto(app.Id, app.Name,
                app.Kind == AppLaunchKind.Msix ? "Msix" : "Shell",
                app.Target, iconPath));
        }

        var deduped = AppCatalogCache.DedupeByName(dtos);
        AppCatalogCache.Save(cachePath, deduped);

        _catalog = MergeBuiltIn(deduped
            .Select(dto => new AppEntry(dto.Id, dto.Name, dto.Kind, dto.IconPath ?? string.Empty)));

        return _catalog;
    }

    /// <summary>
    /// Встроенные приложения Mono + обнаруженные (по имени, без дублей).
    /// Встроенные имеют приоритет и стабильный порядок.
    /// </summary>
    private static List<AppEntry> MergeBuiltIn(IEnumerable<AppEntry> discovered)
    {
        var result = MonoAppCatalog.All
            .Select(app => new AppEntry(app.Id, app.Name, MonoAppCatalog.Kind,
                iconPath: string.Empty, glyph: app.Glyph))
            .ToList();

        var builtInNames = new HashSet<string>(
            result.Select(e => e.Name), StringComparer.OrdinalIgnoreCase);

        result.AddRange(discovered
            .Where(e => !builtInNames.Contains(e.Name))
            .OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase));

        return result;
    }

    /// <summary>Фильтр каталога по подстроке имени (пустой запрос — всё).</summary>
    public static IEnumerable<AppEntry> Search(IEnumerable<AppEntry> catalog, string? query)
        => catalog.Where(entry => MonoPathMatcher.Matches(entry.Name, query));

    /// <summary>
    /// Запуск приложения. Встроенные приложения Mono открываются страницей
    /// внутри оболочки (сообщение), остальные — процессом Windows.
    /// </summary>
    public Task<bool> LaunchAsync(AppEntry entry)
    {
        if (MonoAppCatalog.IsMonoApp(entry.Id) || entry.Kind == MonoAppCatalog.Kind)
        {
            WeakReferenceMessenger.Default.Send(new MonoDesktop.Messages.OpenMonoAppMessage(entry.Id));
            return Task.FromResult(true);
        }

        return AppLauncher.LaunchAsync(entry.Kind, entry.Id);
    }

    private static string GetCachePath()
        => MonoDataPaths.Default.AppCatalogFile;
}
