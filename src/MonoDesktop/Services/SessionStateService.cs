using System;
using System.IO;
using MonoDesktop.Core;

namespace MonoDesktop.Services;
/// <summary>
/// Состояние сессии Mono (Stage 8.2): кэш последнего снимка + атомарная запись
/// в session.json (VersionedFile/AtomicFile — все гарантии 8.4).
/// Кэш обновляется при КАЖДОМ изменении страницы/папки/режима окна; запись
/// идемпотентна, сбои диска проглатываются — сессия не может помешать закрытию
/// приложения или завершению Windows.
///
/// Потокобезопасно: Update*/Save могут вызываться из любого потока
/// (в т.ч. из SystemEvents.SessionEnding, работающего вне UI-потока —
/// обработчик НЕ обращается к UI, только к простым полям кэша).
/// </summary>
public sealed class SessionStateService
{
    private readonly string _storePath;
    private readonly object _gate = new();
    private SessionStateDto _current = new(
        MonoPage.Desktop, FilesPath: null, IsFullScreen: true, SavedUtc: string.Empty);

    public SessionStateService(string? storePath = null)
        => _storePath = storePath ?? MonoDataPaths.Default.SessionFile;

    /// <summary>Сменилась страница оболочки.</summary>
    public void UpdatePage(MonoPage page)
    {
        lock (_gate)
        {
            _current = _current with { LastPage = page };
            SaveCurrent();
        }
    }

    /// <summary>Сменилась текущая папка Mono Files.</summary>
    public void UpdateFilesPath(string? path)
    {
        lock (_gate)
        {
            _current = _current with { FilesPath = string.IsNullOrWhiteSpace(path) ? null : path };
            SaveCurrent();
        }
    }

    /// <summary>Сменился режим окна (полноэкранный/оконный).</summary>
    public void UpdateFullScreen(bool isFullScreen)
    {
        lock (_gate)
        {
            _current = _current with { IsFullScreen = isFullScreen };
            SaveCurrent();
        }
    }

    /// <summary>
    /// Стартовая папка Mono Files из восстановленной сессии (Stage 8.2.3).
    /// Приоритет над стартовой папкой из настроек (решение владельца);
    /// null — сессии нет/папка недоступна → настройки. Читается конструктором
    /// FilesViewModel единожды при создании VM.
    /// </summary>
    public string? PendingFilesStartPath { get; private set; }

    /// <summary>
    /// Отказ от восстановления («Начать заново» / Safe Mode, Stage 8.3.4):
    /// папка сессии больше не применяется в этом запуске. Файл session.json
    /// НЕ изменяется, НЕ удаляется и НЕ перезаписывается.
    /// </summary>
    public void ClearPendingFilesStartPath() => PendingFilesStartPath = null;

    /// <summary>
    /// Восстановление при старте: чтение session.json + валидация
    /// (<see cref="SessionStateStore.ResolveRestoredState"/>, доступность папки
    /// через Directory.Exists). Никогда не бросает: сбой чтения → состояние
    /// по умолчанию (Рабочий стол, полноэкранный, папка из настроек).
    /// <paramref name="wasUncleanShutdown"/> передаётся из RecoveryService
    /// (heartbeat-детект); решение о диалоге/safe mode принимает ShellWindow (8.3.4).
    /// </summary>
    public RestoredSessionState LoadRestored(bool wasUncleanShutdown = false)
    {
        try
        {
            var resolved = SessionStateStore.ResolveRestoredState(
                SessionStateStore.Load(_storePath),
                path => path is not null && Directory.Exists(path),
                wasUncleanShutdown);

            PendingFilesStartPath = resolved.FilesPath;
            return resolved;
        }
        catch (Exception)
        {
            PendingFilesStartPath = null;
            return new RestoredSessionState(MonoPage.Desktop, null, IsFullScreen: true);
        }
    }

    /// <summary>
    /// Подавление записи на диск (Stage 8.3.4): пока пользователь не выбрал
    /// «Восстановить / Начать заново», исходный session.json НЕ перезаписывается.
    /// Кэш в памяти при этом обновляется как обычно.
    /// </summary>
    public bool SuppressWrites
    {
        get => _suppressWrites;
        set => _suppressWrites = value;
    }

    private volatile bool _suppressWrites;

    /// <summary>
    /// Записывает текущий кэш на диск. Не бросает: недоступный диск/файл
    /// не должен блокировать закрытие Mono или завершение Windows.
    /// </summary>
    public void Save()
    {
        lock (_gate)
        {
            SaveCurrent();
        }
    }

    private void SaveCurrent()
    {
        if (_suppressWrites)
        {
            return; // исходный снимок сохраняется нетронутым до решения пользователя
        }

        try
        {
            SessionStateStore.Save(_storePath, _current with
            {
                SavedUtc = DateTime.UtcNow.ToString("O"),
            });
        }
        catch (Exception ex)
        {
            // Сессия — вспомогательные данные; сбой записи не критичен.
            System.Diagnostics.Debug.WriteLine($"[Session] save failed: {ex.Message}");
        }
    }
}
