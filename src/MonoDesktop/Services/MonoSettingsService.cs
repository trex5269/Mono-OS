using System;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using MonoDesktop.Core;
using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.Services;

/// <summary>
/// Настройки Mono: стартовая папка Mono Files, автоскрытие Dock.
/// Тема — через ThemeService (реестр, отдельный механизм).
/// Хранение — %LocalAppData%\MonoOS\settings.json (Core/SettingsStore).
/// </summary>
public sealed class MonoSettingsService : ObservableObject
{
    // Единая точка путей данных Mono (Stage 8.4) — не конструируем пути вручную.
    private static readonly string StorePath = MonoDataPaths.Default.SettingsFile;

    private readonly ThemeService _themeService;

    private string _filesStartFolder =
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    private bool _dockAutoHide = true;

    private double _dockMagnification = SettingsDto.DefaultDockMagnification;

    private DockPosition _dockPosition = DockPosition.Bottom;

    public MonoSettingsService(ThemeService themeService)
    {
        _themeService = themeService;
    }

    /// <summary>Текущий режим темы (Default = следовать системе).</summary>
    public Theme ThemeMode => _themeService.CurrentTheme;

    /// <summary>Установить режим темы (ThemeService сам сохраняет в реестр).</summary>
    public void SetThemeMode(Theme mode) => _themeService.SetTheme(mode);

    /// <summary>
    /// Dock скрывается при работе с приложением и появляется у нижней кромки
    /// (Stage 11.3). false — панель видна всегда. Настройка сохраняется сразу.
    /// </summary>
    public bool DockAutoHide
    {
        get => _dockAutoHide;
        set
        {
            if (_dockAutoHide == value)
            {
                return;
            }

            _dockAutoHide = value;
            OnPropertyChanged(nameof(DockAutoHide));
            Save();
        }
    }

    /// <summary>
    /// Край экрана, к которому прикреплён Dock (Stage 13.1).
    /// Сохраняется сразу; оболочка перестраивает раскладку по событию
    /// PropertyChanged, не перезапуская приложение.
    /// </summary>
    public DockPosition DockPosition
    {
        get => _dockPosition;
        set
        {
            if (_dockPosition == value)
            {
                return;
            }

            _dockPosition = value;
            OnPropertyChanged(nameof(DockPosition));
            Save();
        }
    }

    public double DockMagnification
    {
        get => _dockMagnification;
        set
        {
            var magnitude = NormalizeDockMagnification(value);
            if (_dockMagnification != magnitude)
            {
                _dockMagnification = magnitude;
                OnPropertyChanged(nameof(DockMagnification));
                Save();
            }
        }
    }

    private static double NormalizeDockMagnification(double value)
        => double.IsFinite(value) ? Math.Clamp(value, 0, 40) : SettingsDto.DefaultDockMagnification;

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

        // Поле читается с дефолтом true для файлов прежних версий Mono,
        // где его ещё не было (обратная совместимость без миграции).
        _dockAutoHide = dto.DockAutoHide;
        _dockMagnification = NormalizeDockMagnification(dto.DockMagnification);

        // Некорректное/отсутствующее значение не должно ломать Dock:
        // Enum.IsDefined отсекает мусор из вручную правленого JSON.
        _dockPosition = Enum.IsDefined(dto.DockPosition)
            ? dto.DockPosition
            : DockPosition.Bottom;
    }

    private void Save()
        => SettingsStore.Save(StorePath,
            new SettingsDto(_filesStartFolder, _dockAutoHide, _dockPosition, _dockMagnification));
}
