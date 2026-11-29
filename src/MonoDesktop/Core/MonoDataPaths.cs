using System;
using System.IO;

namespace MonoDesktop.Core;

/// <summary>
/// ЕДИНСТВЕННАЯ точка знаний о путях данных Mono OS (Stage 8.4).
/// Все хранилища (%LocalAppData%\MonoOS\…) берут пути только отсюда;
/// отдельные Path.Combine с «MonoOS» вне этого класса запрещены.
/// <see cref="Default"/> — продакшен; конструктор с корнем — для тестов.
/// </summary>
public sealed record MonoDataPaths
{
    /// <summary>Корень данных Mono OS: %LocalAppData%\MonoOS.</summary>
    public string Root { get; }

    /// <summary>Продакшен-пути (реальный профиль пользователя).</summary>
    public static MonoDataPaths Default { get; } = new(DefaultRoot());

    public MonoDataPaths(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        Root = root;
    }

    /// <summary>Хранилище настроек (MonoSettingsService → SettingsStore).</summary>
    public string SettingsFile => Path.Combine(Root, "settings.json");

    /// <summary>Хранилище закреплений дока (DockService → PinnedAppsStore).</summary>
    public string PinnedFile => Path.Combine(Root, "pinned.json");

    /// <summary>Кэш каталога приложений (AppLibraryService → AppCatalogCache).</summary>
    public string AppCatalogFile => Path.Combine(Root, "appcatalog.json");

    /// <summary>Журнал файловых операций Mono Files (Stage 8.4.5).</summary>
    public string OperationsFile => Path.Combine(Root, "operations.json");

    /// <summary>Снимок состояния сессии (Stage 8.2): страница, папка Files, режим окна.</summary>
    public string SessionFile => Path.Combine(Root, "session.json");

    /// <summary>Heartbeat живого процесса Mono (Stage 8.3): детект аварийного завершения.</summary>
    public string HeartbeatFile => Path.Combine(Root, "heartbeat.json");

    /// <summary>Счётчик подряд аварийных стартов для Safe Mode (Stage 8.3).</summary>
    public string RecoveryStateFile => Path.Combine(Root, "recovery.json");

    /// <summary>Ярлыки рабочего стола Mono (Stage 9.1).</summary>
    public string DesktopShortcutsFile => Path.Combine(Root, "desktop.json");

    /// <summary>История вычислений Mono Calculator (Stage 9.2).</summary>
    public string CalculatorHistoryFile => Path.Combine(Root, "calculator-history.json");

    /// <summary>Заметки Mono Notes (Stage 9.3).</summary>
    public string NotesFile => Path.Combine(Root, "notes.json");

    /// <summary>Закладки Mono Browser (Stage 9.4).</summary>
    public string BrowserBookmarksFile => Path.Combine(Root, "browser-bookmarks.json");

    /// <summary>История Mono Browser (Stage 9.4).</summary>
    public string BrowserHistoryFile => Path.Combine(Root, "browser-history.json");

    /// <summary>Профиль WebView2 (куки, кэш, localStorage) — отдельно от Edge.</summary>
    public string BrowserUserDataDirectory => Path.Combine(Root, "browser-data");

    /// <summary>Кэш иконок приложений/окон (Platform/IconCache, PNG-файлы).</summary>
    public string IconsDirectory => Path.Combine(Root, "icons");

    /// <summary>Каталог логов и отчётов о падениях (Stage 8.3/8.6).</summary>
    public string LogsDirectory => Path.Combine(Root, "logs");

    /// <summary>Каталог ручных резервных копий (Stage 8.5).</summary>
    public string BackupsDirectory => Path.Combine(Root, "backups");

    /// <summary>
    /// Легаси-лог диагностики Stage 6.2 (%TEMP%\mono_crash.log).
    /// Путь сохранён прежним, чтобы существующий лог продолжал работать;
    /// постоянное место будет назначено при переезде логов (Stage 8.6).
    /// </summary>
    public string LegacyCrashLog => Path.Combine(Path.GetTempPath(), "mono_crash.log");

    /// <summary>Корень по умолчанию: %LocalAppData%\MonoOS.</summary>
    public static string DefaultRoot()
        => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MonoOS");
}
