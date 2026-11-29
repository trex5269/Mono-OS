using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.MonoFiles.ViewModels;

/// <summary>ViewModel страницы настроек Mono.</summary>
public partial class SettingsViewModel : ObservableObject
{
    private readonly ThemeService _themeService;
    private readonly MonoSettingsService _settings;
    private readonly SystemInfoService _systemInfo;
    private readonly DataRecoveryService _recovery;

    public SettingsViewModel(
        ThemeService themeService,
        MonoSettingsService settings,
        SystemInfoService systemInfo,
        DataRecoveryService recovery)
    {
        _themeService = themeService;
        _settings = settings;
        _systemInfo = systemInfo;
        _recovery = recovery;

        SystemInfoText = $"{systemInfo.WindowsVersion} · {systemInfo.Architecture} · Mono OS {systemInfo.AppVersion}";
        FilesStartFolder = settings.FilesStartFolder;
        DockAutoHide = settings.DockAutoHide;
    }

    // Тема: три радио
    [ObservableProperty]
    private bool _isSystemMode;

    [ObservableProperty]
    private bool _isLightMode;

    [ObservableProperty]
    private bool _isDarkMode;

    /// <summary>Стартовая папка Mono Files.</summary>
    [ObservableProperty]
    private string _filesStartFolder = string.Empty;

    /// <summary>
    /// Dock скрывается при работе с приложением и появляется у нижней кромки
    /// (Stage 11.3). Двусторонне связан с переключателем на странице настроек.
    /// </summary>
    [ObservableProperty]
    private bool _dockAutoHide = true;

    /// <summary>Системная информация.</summary>
    public string SystemInfoText { get; }

    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>Загрузка настроек при открытии страницы.</summary>
    public void Load()
    {
        IsSystemMode = _themeService.CurrentTheme == Theme.Default;
        IsLightMode = _themeService.CurrentTheme == Theme.Light;
        IsDarkMode = _themeService.CurrentTheme == Theme.Dark;
        FilesStartFolder = _settings.FilesStartFolder;
        DockAutoHide = _settings.DockAutoHide;

        // Уведомление о самовосстановлении файлов данных (Stage 8.4.4).
        if (_recovery.HasNotices)
        {
            StatusText = _recovery.GetNoticeLine();
        }
    }

    partial void OnDockAutoHideChanged(bool value)
    {
        // Сохраняется сразу: настройка вступает в силу без «Применить».
        _settings.DockAutoHide = value;
    }

    partial void OnIsSystemModeChanged(bool value)
    {
        if (value) _settings.SetThemeMode(Theme.Default);
    }

    partial void OnIsLightModeChanged(bool value)
    {
        if (value) _settings.SetThemeMode(Theme.Light);
    }

    partial void OnIsDarkModeChanged(bool value)
    {
        if (value) _settings.SetThemeMode(Theme.Dark);
    }

    /// <summary>Сохранить стартовую папку.</summary>
    [RelayCommand]
    private void SaveFilesStartFolder()
    {
        if (!string.IsNullOrWhiteSpace(FilesStartFolder)
            && System.IO.Directory.Exists(FilesStartFolder.Trim()))
        {
            _settings.FilesStartFolder = FilesStartFolder.Trim();
            StatusText = "Сохранено.";
        }
        else
        {
            StatusText = "Папка не существует.";
        }
    }
}

/// <summary>Строка выбора режима темы.</summary>
public sealed record ThemeModeItem(Theme Mode, string Title, string Hint);
