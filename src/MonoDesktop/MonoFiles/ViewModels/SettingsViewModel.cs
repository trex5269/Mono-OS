using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MonoDesktop.Core;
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
        DockMagnification = settings.DockMagnification;
        DockPosition = settings.DockPosition;
        IsDockBottom = DockPosition == DockPosition.Bottom;
        IsDockTop = DockPosition == DockPosition.Top;
        IsDockLeft = DockPosition == DockPosition.Left;
        IsDockRight = DockPosition == DockPosition.Right;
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

    /// <summary>
    /// Край экрана для Dock (Stage 13.1). Четыре радио: снизу/сверху/слева/справа.
    /// Изменение применяется сразу и сохраняется.
    /// </summary>
    [ObservableProperty]
    private DockPosition _dockPosition = DockPosition.Bottom;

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
        DockMagnification = _settings.DockMagnification;
        DockPosition = _settings.DockPosition;

        // Радио-кнопки выставляются явно: OnDockPositionChanged не сработает,
        // если значение не изменилось (например, повторное открытие Settings).
        IsDockBottom = DockPosition == DockPosition.Bottom;
        IsDockTop = DockPosition == DockPosition.Top;
        IsDockLeft = DockPosition == DockPosition.Left;
        IsDockRight = DockPosition == DockPosition.Right;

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

    [ObservableProperty]
    public partial double DockMagnification { get; set; }

    partial void OnDockMagnificationChanged(double value)
        => _settings.DockMagnification = value;

    partial void OnDockPositionChanged(DockPosition value)
    {
        // Сохраняется сразу; оболочка перестраивает Dock по событию сервиса.
        _settings.DockPosition = value;

        // Радио-кнопки связаны с этими флагами: держим их в согласии с моделью.
        IsDockBottom = value == DockPosition.Bottom;
        IsDockTop = value == DockPosition.Top;
        IsDockLeft = value == DockPosition.Left;
        IsDockRight = value == DockPosition.Right;
    }

    // ================== Положение Dock (Stage 13.1) ==================

    [ObservableProperty]
    private bool _isDockBottom = true;

    [ObservableProperty]
    private bool _isDockTop;

    [ObservableProperty]
    private bool _isDockLeft;

    [ObservableProperty]
    private bool _isDockRight;

    partial void OnIsDockBottomChanged(bool value)
    {
        if (value) DockPosition = DockPosition.Bottom;
    }

    partial void OnIsDockTopChanged(bool value)
    {
        if (value) DockPosition = DockPosition.Top;
    }

    partial void OnIsDockLeftChanged(bool value)
    {
        if (value) DockPosition = DockPosition.Left;
    }

    partial void OnIsDockRightChanged(bool value)
    {
        if (value) DockPosition = DockPosition.Right;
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
