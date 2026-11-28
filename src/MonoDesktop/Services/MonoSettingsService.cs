using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using MonoDesktop.Core;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.Services;

/// <summary>
/// Настройки Mono: стартовая папка Mono Files.
/// Тема — через ThemeService (реестр, отдельный механизм).
/// Хранение — %LocalAppData%\MonoOS\settings.json (Core/SettingsStore).
/// </summary>
public sealed class MonoSettingsService : ObservableObject
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MonoOS", "settings.json");

    private readonly ThemeService _themeService;

    private string _filesStartFolder =
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public MonoSettingsService(ThemeService themeService)
    {
        _themeService = themeService;
    }

    /// <summary>Текущий режим темы (Default = следовать системе).</summary>
    public Theme ThemeMode => _themeService.CurrentTheme;

    /// <summary>Установить режим темы (ThemeService сам сохраняет в реестр).</summary>
    public void SetThemeMode(Theme mode) => _themeService.SetTheme(mode);

    /// <summary>Стартовая папка Mono Files.</summary>
    public string FilesStartFolder
    {
        get => _filesStartFolder;
        set
        {
            if (!string.IsNullOrWhiteSpace(value) && Directory.Exists(value))
            {
                _filesStartFolder = value;
                OnPropertyChanged(nameof(FilesStartFolder));
                Save();
            }
        }
    }

    /// <summary>Загрузка настроек при старте.</summary>
    public void Initialize()
    {
        var dto = SettingsStore.Load(StorePath);
        if (dto is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(dto.FilesStartFolder)
            && Directory.Exists(dto.FilesStartFolder))
        {
            _filesStartFolder = dto.FilesStartFolder;
        }
    }

    private void Save()
        => SettingsStore.Save(StorePath, new SettingsDto(_filesStartFolder));
}
