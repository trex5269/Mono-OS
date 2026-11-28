using System;
using System.Diagnostics;
using System.IO;
using MonoDesktop.Core;
using MonoDesktop.Platform;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// HeartbeatStore + RecoveryStateStore + ProcessIdentityInterop (Stage 8.3.1).
/// Все данные — генерируемые, каждая проверка — в собственной временной папке.
/// </summary>
public sealed class HeartbeatTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_heartbeat_tests_" + Guid.NewGuid().ToString("N"));

    private string HeartbeatPath => Path.Combine(_dir, "heartbeat.json");
    private string RecoveryPath => Path.Combine(_dir, "recovery.json");

    public HeartbeatTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static HeartbeatDto Alive(bool cleanExit = false)
        => new("owner-1", 4242, @"C:\Apps\MonoDesktop.exe",
            "2026-11-28T20:00:00.0000000Z", "2026-11-28T20:05:00.0000000Z", cleanExit);

    private static readonly Func<HeartbeatDto, bool> Dead = _ => false;
    private static readonly Func<HeartbeatDto, bool> AliveFn = _ => true;

    // ================== Оценка предыдущего heartbeat ==================

    [Fact]
    public void No_file_is_first_run_and_ownership_available()
    {
        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, Dead);

        Assert.Equal(HeartbeatHealth.FirstRun, evaluation.Health);
        Assert.True(evaluation.CanOwnHeartbeat);
        Assert.Null(evaluation.Previous);
    }

    [Fact]
    public void Clean_exit_previous_run_is_not_an_accident()
    {
        VersionedFile.Write(HeartbeatPath, Alive(cleanExit: true));

        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, Dead);

        Assert.Equal(HeartbeatHealth.CleanExit, evaluation.Health);
        Assert.True(evaluation.CanOwnHeartbeat);
    }

    [Fact]
    public void Unclean_exit_with_dead_process_is_possibly_unclean()
    {
        VersionedFile.Write(HeartbeatPath, Alive(cleanExit: false));

        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, Dead);

        Assert.Equal(HeartbeatHealth.PossiblyUnclean, evaluation.Health);
        Assert.True(evaluation.CanOwnHeartbeat);
    }

    [Fact]
    public void Second_instance_alive_cannot_take_ownership()
    {
        VersionedFile.Write(HeartbeatPath, Alive(cleanExit: false));

        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, AliveFn);

        // Второй экземпляр НЕ перезаписывает heartbeat первого.
        Assert.Equal(HeartbeatHealth.AnotherInstanceAlive, evaluation.Health);
        Assert.False(evaluation.CanOwnHeartbeat);
    }

    [Fact]
    public void Corrupt_heartbeat_is_unreadable_not_accident()
    {
        File.WriteAllText(HeartbeatPath, "{broken");

        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, Dead);

        // Метаданные не наказывают: не авария.
        Assert.Equal(HeartbeatHealth.Unreadable, evaluation.Health);
        Assert.True(evaluation.CanOwnHeartbeat);
    }

    [Fact]
    public void Future_version_heartbeat_is_unreadable_and_not_overwritten_before_takeover()
    {
        var future = """{"v":55,"data":{"pid":1}}""";
        File.WriteAllText(HeartbeatPath, future);

        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, Dead);

        Assert.Equal(HeartbeatHealth.Unreadable, evaluation.Health);
        Assert.Equal(future, File.ReadAllText(HeartbeatPath).Trim());
    }

    // ================== Владение и запись ==================

    [Fact]
    public void Begin_ownership_persists_new_heartbeat()
    {
        var hb = HeartbeatStore.Create("owner-1", 100,
            @"C:\Apps\MonoDesktop.exe", DateTime.UtcNow, DateTime.UtcNow);

        HeartbeatStore.BeginOwnership(HeartbeatPath, hb);

        var loaded = HeartbeatStore.Load(HeartbeatPath);
        Assert.NotNull(loaded);
        Assert.Equal("owner-1", loaded!.OwnerId);
        Assert.False(loaded.CleanExit);
    }

    [Fact]
    public void Begin_ownership_rejects_clean_exit_initial_state()
    {
        var hb = HeartbeatStore.Create("owner-1", 100, "exe", DateTime.UtcNow, DateTime.UtcNow)
                 with { CleanExit = true };

        Assert.Throws<ArgumentException>(() => HeartbeatStore.BeginOwnership(HeartbeatPath, hb));
    }

    [Fact]
    public void TryUpdateLastSeen_only_for_owner()
    {
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("owner-1", 100, "exe", DateTime.UtcNow, DateTime.UtcNow));

        Assert.True(HeartbeatStore.TryUpdateLastSeen(HeartbeatPath, "owner-1", DateTime.UtcNow));
        Assert.False(HeartbeatStore.TryUpdateLastSeen(HeartbeatPath, "owner-other", DateTime.UtcNow));

        // Чужой не перезаписал файл: владелец прежний.
        Assert.Equal("owner-1", HeartbeatStore.Load(HeartbeatPath)!.OwnerId);
    }

    [Fact]
    public void Clean_exit_marked_only_by_owner()
    {
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("owner-1", 100, "exe", DateTime.UtcNow, DateTime.UtcNow));

        Assert.False(HeartbeatStore.TryMarkCleanExit(HeartbeatPath, "intruder"));
        Assert.False(HeartbeatStore.Load(HeartbeatPath)!.CleanExit);

        Assert.True(HeartbeatStore.TryMarkCleanExit(HeartbeatPath, "owner-1"));
        Assert.True(HeartbeatStore.Load(HeartbeatPath)!.CleanExit);
    }

    [Fact]
    public void Clean_exit_flag_not_lost_by_later_heartbeat_update()
    {
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("owner-1", 100, "exe", DateTime.UtcNow, DateTime.UtcNow));
        HeartbeatStore.TryMarkCleanExit(HeartbeatPath, "owner-1");

        // Попытка "продолжить" heartbeat после clean exit другим владельцем отклоняется.
        Assert.False(HeartbeatStore.TryUpdateLastSeen(HeartbeatPath, "other", DateTime.UtcNow));
        Assert.True(HeartbeatStore.Load(HeartbeatPath)!.CleanExit);
    }

    // ================== Счётчик аварий / Safe Mode ==================

    [Fact]
    public void Recovery_counter_increments_and_resets()
    {
        Assert.Equal(0, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);

        RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);
        var second = RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);
        Assert.Equal(2, second.ConsecutiveUncleanStarts);
        Assert.NotNull(second.LastUncleanUtc);

        var reset = RecoveryStateStore.RegisterCleanExit(RecoveryPath);
        Assert.Equal(0, reset.ConsecutiveUncleanStarts);
        Assert.Null(reset.LastUncleanUtc);
    }

    [Fact]
    public void Safe_mode_recommended_only_at_threshold()
    {
        Assert.False(RecoveryStateStore.IsSafeModeRecommended(new RecoveryStateDto(0, null)));
        Assert.False(RecoveryStateStore.IsSafeModeRecommended(new RecoveryStateDto(2, "x")));
        Assert.True(RecoveryStateStore.IsSafeModeRecommended(
            new RecoveryStateDto(RecoveryStateStore.SafeModeThreshold, "x")));
        Assert.True(RecoveryStateStore.IsSafeModeRecommended(
            new RecoveryStateDto(RecoveryStateStore.SafeModeThreshold + 5, "x")));
    }

    [Fact]
    public void Corrupt_recovery_state_loads_as_zero()
    {
        File.WriteAllText(RecoveryPath, "{broken");

        Assert.Equal(0, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);
    }

    [Fact]
    public void Corrupt_recovery_state_increment_restarts_from_safe_zone()
    {
        File.WriteAllText(RecoveryPath, "{broken");

        // Битый счётчик не блокирует работу: считаем с нуля.
        var next = RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);

        Assert.Equal(1, next.ConsecutiveUncleanStarts);

        // ОСОЗНАННОЕ отличие от пользовательских хранилищ (8.4.4): метаданные
        // процессов не создают .corrupt-копий (это не пользовательские данные,
        // копии лишь засоряли бы каталог). Файл просто перезаписан валидным.
        Assert.Empty(Directory.GetFiles(_dir, "recovery.json.corrupt-*"));
        Assert.Equal(1, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);
    }

    // ================== Метаданные: никакого .bak-воскрешения (8.3.3) ==================

    [Fact]
    public void Deleted_heartbeat_does_not_resurrect_stale_backup()
    {
        // Аварийный heartbeat, затем штатный выход (создаёт .bak с аварийной версией).
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("owner-1", 100, "exe", DateTime.UtcNow, DateTime.UtcNow));
        HeartbeatStore.TryMarkCleanExit(HeartbeatPath, "owner-1");
        Assert.True(File.Exists(HeartbeatPath + ".bak"));

        // Пользователь/система удалили основной файл — метаданных больше нет.
        File.Delete(HeartbeatPath);

        var evaluation = HeartbeatStore.Evaluate(HeartbeatPath, Dead);

        // НЕ FirstRun из .bak, а честный FirstRun без старого состояния.
        Assert.Equal(HeartbeatHealth.FirstRun, evaluation.Health);
        Assert.Null(evaluation.Previous);
    }

    [Fact]
    public void Deleted_recovery_state_does_not_resurrect_stale_streak()
    {
        RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);
        RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);
        Assert.True(File.Exists(RecoveryPath + ".bak"));

        File.Delete(RecoveryPath);

        // Старый streak из .bak не воскресает — счёт с нуля, без ложного Safe Mode.
        Assert.Equal(0, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);
        Assert.False(RecoveryStateStore.IsSafeModeRecommended(
            RecoveryStateStore.Load(RecoveryPath)));
    }

    [Fact]
    public void ReadPrimaryOnly_ignores_backup_but_restores_user_stores()
    {
        // Метаданные: только основной файл.
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("owner-1", 100, "exe", DateTime.UtcNow, DateTime.UtcNow));
        HeartbeatStore.TryMarkCleanExit(HeartbeatPath, "owner-1");
        File.Delete(HeartbeatPath);
        Assert.Null(HeartbeatStore.Load(HeartbeatPath));

        // Пользовательские хранилища продолжают восстанавливаться из .bak (8.4.4):
        // вторая запись положила в .bak ПРЕДЫДУЩУЮ версию, поэтому после удаления
        // основного файла данные восстанавливаются именно из неё.
        var settingsPath = Path.Combine(_dir, "settings.json");
        SettingsStore.Save(settingsPath, new SettingsDto("C:\\Keep"));
        SettingsStore.Save(settingsPath, new SettingsDto("C:\\New"));
        File.Delete(settingsPath);
        Assert.Equal("C:\\Keep", SettingsStore.Load(settingsPath)!.FilesStartFolder);
    }

    // ================== ProcessIdentityInterop ==================

    [Fact]
    public void Current_test_process_is_detected_as_alive()
    {
        var identity = ProcessIdentityInterop.TryGet(Environment.ProcessId);

        Assert.NotNull(identity);
        Assert.Equal(Environment.ProcessId, identity!.Pid);
    }

    [Fact]
    public void Nonexistent_pid_is_not_alive()
    {
        // PID, заведомо не существующий (выше максимума практических значений).
        Assert.Null(ProcessIdentityInterop.TryGet(999_999));
    }

    [Fact]
    public void Heartbeat_with_wrong_exe_path_is_not_considered_alive()
    {
        var self = Process.GetCurrentProcess();
        string? exePath = null;
        try
        {
            exePath = self.MainModule?.FileName;
        }
        catch (Exception)
        {
        }

        if (string.IsNullOrWhiteSpace(exePath))
        {
            return; // окружение без доступа к MainModule — проверка неприменима
        }

        var hb = new HeartbeatDto(
            "owner", Environment.ProcessId,
            @"C:\Definitely\Not\Same\MonoDesktop.exe",
            DateTime.UtcNow.ToString("O"),
            DateTime.UtcNow.ToString("O"),
            CleanExit: false);

        // PID жив, но путь другой → это НЕ наш процесс (PID-reuse).
        Assert.False(ProcessIdentityInterop.IsHeartbeatOwnerAlive(hb));
    }

    [Fact]
    public void Heartbeat_with_matching_exe_path_is_alive()
    {
        var self = Process.GetCurrentProcess();
        string? exePath = null;
        DateTime? startTime = null;
        try
        {
            exePath = self.MainModule?.FileName;
            startTime = self.StartTime;
        }
        catch (Exception)
        {
        }

        if (string.IsNullOrWhiteSpace(exePath) || startTime is null)
        {
            return; // окружение без доступа — проверка неприменима
        }

        var hb = new HeartbeatDto(
            "owner", Environment.ProcessId, exePath!,
            startTime.Value.ToUniversalTime().ToString("O"),
            DateTime.UtcNow.ToString("O"),
            CleanExit: false);

        Assert.True(ProcessIdentityInterop.IsHeartbeatOwnerAlive(hb));
    }

    [Fact]
    public void Heartbeat_with_stale_start_time_is_not_alive()
    {
        var self = Process.GetCurrentProcess();
        string? exePath = null;
        try
        {
            exePath = self.MainModule?.FileName;
        }
        catch (Exception)
        {
        }

        if (string.IsNullOrWhiteSpace(exePath))
        {
            return;
        }

        // Тот же PID и путь, но время старта «древнее» → PID переиспользован.
        var hb = new HeartbeatDto(
            "owner", Environment.ProcessId, exePath!,
            DateTime.UtcNow.AddHours(-5).ToString("O"),
            DateTime.UtcNow.ToString("O"),
            CleanExit: false);

        Assert.False(ProcessIdentityInterop.IsHeartbeatOwnerAlive(hb));
    }
}
