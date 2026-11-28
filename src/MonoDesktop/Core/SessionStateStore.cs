using System;
using System.IO;

namespace MonoDesktop.Core;

/// <summary>Страница оболочки, открытая в момент сохранения сессии.</summary>
public enum MonoPage
{
    /// <summary>Рабочий стол.</summary>
    Desktop,

    /// <summary>Mono Files.</summary>
    Files,

    /// <summary>Настройки. НЕ восстанавливается (решение владельца):
    /// при чтении трактуется как Desktop, но корректно сохраняется.</summary>
    Settings,
}

/// <summary>Снимок состояния сессии Mono (Stage 8.2, конверт {"v":1,"data":…}).</summary>
/// <param name="LastPage">Открытая страница.</param>
/// <param name="FilesPath">Текущая папка Mono Files (или «::{Drives}»); null — Файлы не открывались.</param>
/// <param name="IsFullScreen">Был ли полноэкранный режим при закрытии.</param>
/// <param name="SavedUtc">Метка сохранения (диагностика, ISO 8601).</param>
public sealed record SessionStateDto(
    MonoPage LastPage,
    string? FilesPath,
    bool IsFullScreen,
    string SavedUtc);

/// <summary>Восстановленное (валидированное) состояние для применения при старте.</summary>
/// <param name="Page">Страница для навигации (только Desktop/Files — решение владельца).</param>
/// <param name="FilesPath">Папка Mono Files; null — использовать стартовую из настроек.</param>
/// <param name="IsFullScreen">Восстановить полноэкранный/оконный режим.</param>
public sealed record RestoredSessionState(
    MonoPage Page,
    string? FilesPath,
    bool IsFullScreen);

/// <summary>
/// Хранилище состояния сессии (Stage 8.2): атомарно через VersionedFile/AtomicFile
/// (все гарантии 8.4: .bak, .corrupt, UnknownVersion не перезаписывается).
/// Чистая логика — полностью тестируемая.
///
/// Совместимость с 8.3: восстановление сейчас безусловно (файл есть → применяем);
/// <see cref="ResolveRestoredState"/> принимает флаг wasUncleanShutdown — при 8.3
/// он станет сигналом для диалога «Восстановить/Начать заново» и safe-mode
/// БЕЗ изменения формата файла и архитектуры.
///
/// Тема НЕ хранится здесь: у ThemeService собственное хранилище (реестр, Stage 4).
/// OperationJournal при выходе не изменяется и не очищается (решение владельца).
/// </summary>
public static class SessionStateStore
{
    /// <summary>Сохраняет снимок сессии (атомарно, с .bak).</summary>
    public static void Save(string path, SessionStateDto state)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(state);
        VersionedFile.Write(path, state);
    }

    /// <summary>Читает снимок; null — файла нет/битый/несовместимая версия (не бросает).</summary>
    public static SessionStateDto? Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return VersionedFile.ReadRestoring<SessionStateDto>(path).Value;
    }

    /// <summary>
    /// Валидация и приведение снимка к применяемому состоянию.
    /// Правила (решения владельца Stage 8.2):
    /// 1. Восстанавливаются только Desktop и Files (Settings → Desktop).
    /// 2. FilesPath применяется только если папка существует (или это «::{Drives}»);
    ///    иначе — null → вызывающий возьмёт стартовую папку из настроек.
    /// </summary>
    public static RestoredSessionState ResolveRestoredState(
        SessionStateDto? state,
        Func<string?, bool> isPathAccessible,
        bool wasUncleanShutdown = false)
    {
        ArgumentNullException.ThrowIfNull(isPathAccessible);

        // Заглушка-использование флага: реальное применение — Stage 8.3
        // (диалог восстановления/safe-mode). Формат и архитектура не изменятся.
        _ = wasUncleanShutdown;

        if (state is null)
        {
            return new RestoredSessionState(MonoPage.Desktop, FilesPath: null, IsFullScreen: true);
        }

        var page = state.LastPage == MonoPage.Files ? MonoPage.Files : MonoPage.Desktop;

        string? filesPath = null;
        if (page == MonoPage.Files && !string.IsNullOrWhiteSpace(state.FilesPath))
        {
            var candidate = state.FilesPath.Trim();
            var drivesRoot = candidate == "::{Drives}";

            if (drivesRoot || isPathAccessible(candidate))
            {
                filesPath = candidate;
            }
            // Недоступная папка → null: стартовая папка из настроек (решение владельца).
        }

        return new RestoredSessionState(page, filesPath, state.IsFullScreen);
    }
}
