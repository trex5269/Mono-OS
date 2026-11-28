using System;
using System.IO;
using MonoDesktop.Core;
using MonoDesktop.Services;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>
/// StartupDecision (чистая логика) и RecoveryService (жизненный цикл heartbeat)
/// Stage 8.3.3. Все данные — генерируемые, каждая проверка — своя временная папка.
/// </summary>
public sealed class RecoveryServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "mono_recovery_tests_" + Guid.NewGuid().ToString("N"));

    private string HeartbeatPath => Path.Combine(_dir, "heartbeat.json");
    private string RecoveryPath => Path.Combine(_dir, "recovery.json");
    private string SessionPath => Path.Combine(_dir, "session.json");

    public RecoveryServiceTests() => Directory.CreateDirectory(_dir);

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

    private RecoveryService NewService()
        => new(HeartbeatPath, RecoveryPath, SessionPath);

    private void WriteSession()
        => SessionStateStore.Save(SessionPath,
            new SessionStateDto(MonoPage.Files, null, true, "now"));

    // ================== StartupDecision ==================

    [Theory]
    [InlineData(HeartbeatHealth.FirstRun)]
    [InlineData(HeartbeatHealth.CleanExit)]
    [InlineData(HeartbeatHealth.AnotherInstanceAlive)]
    [InlineData(HeartbeatHealth.Unreadable)]
    public void Non_accident_start_applies_session_without_dialog(HeartbeatHealth health)
    {
        var decision = StartupDecision.Decide(health, 0, hasSession: true, safeModeRequestedByUser: false);

        Assert.Equal(RecoveryDialogKind.None, decision.Dialog);
        Assert.False(decision.SafeMode);
        Assert.True(decision.ApplySessionAutomatically);
    }

    [Fact]
    public void Unclean_below_threshold_requests_restore_dialog()
    {
        var decision = StartupDecision.Decide(
            HeartbeatHealth.PossiblyUnclean, uncleanStreak: 1,
            hasSession: true, safeModeRequestedByUser: false);

        Assert.Equal(RecoveryDialogKind.SessionRestore, decision.Dialog);
        Assert.False(decision.SafeMode);
    }

    [Fact]
    public void Unclean_without_session_needs_no_dialog()
    {
        var decision = StartupDecision.Decide(
            HeartbeatHealth.PossiblyUnclean, uncleanStreak: 1,
            hasSession: false, safeModeRequestedByUser: false);

        Assert.Equal(RecoveryDialogKind.None, decision.Dialog);
        Assert.False(decision.ApplySessionAutomatically);
    }

    [Fact]
    public void Third_consecutive_unclean_offers_safe_mode()
    {
        var decision = StartupDecision.Decide(
            HeartbeatHealth.PossiblyUnclean,
            uncleanStreak: RecoveryStateStore.SafeModeThreshold,
            hasSession: true, safeModeRequestedByUser: false);

        Assert.Equal(RecoveryDialogKind.SafeMode, decision.Dialog);
        Assert.True(decision.SafeMode);
        Assert.False(decision.ApplySessionAutomatically);
    }

    [Fact]
    public void Explicit_safe_mode_skips_restore_silently()
    {
        var decision = StartupDecision.Decide(
            HeartbeatHealth.CleanExit, 0, hasSession: true, safeModeRequestedByUser: true);

        Assert.True(decision.SafeMode);
        Assert.Equal(RecoveryDialogKind.None, decision.Dialog);
        Assert.False(decision.ApplySessionAutomatically);
    }

    // ================== RecoveryService: первый старт ==================

    [Fact]
    public void First_run_takes_ownership_without_accident()
    {
        using var service = NewService();

        var assessment = service.AssessStartupAndBeginTracking();

        Assert.Equal(HeartbeatHealth.FirstRun, assessment.Health);
        Assert.False(assessment.SafeMode);
        Assert.Equal(0, assessment.UncleanStreak);

        var heartbeat = HeartbeatStore.Load(HeartbeatPath);
        Assert.NotNull(heartbeat);
        Assert.False(heartbeat!.CleanExit);
        Assert.Equal(Environment.ProcessId, heartbeat.Pid);
    }

    [Fact]
    public void Clean_exit_previous_run_is_not_an_accident_and_streak_stays_zero()
    {
        // Прошлый запуск завершился штатно.
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("old", 1, "exe", DateTime.UtcNow, DateTime.UtcNow));
        HeartbeatStore.TryMarkCleanExit(HeartbeatPath, "old");

        using var service = NewService();
        var assessment = service.AssessStartupAndBeginTracking();

        Assert.Equal(HeartbeatHealth.CleanExit, assessment.Health);
        Assert.Equal(0, assessment.UncleanStreak);
    }

    [Fact]
    public void Unclean_start_increments_streak_and_new_process_takes_ownership()
    {
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("dead", 999_999, "exe", DateTime.UtcNow, DateTime.UtcNow));

        using var service = NewService();
        var assessment = service.AssessStartupAndBeginTracking();

        Assert.Equal(HeartbeatHealth.PossiblyUnclean, assessment.Health);
        Assert.Equal(1, assessment.UncleanStreak);
        Assert.Equal(1, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);

        var heartbeat = HeartbeatStore.Load(HeartbeatPath);
        Assert.NotNull(heartbeat);
        Assert.NotEqual("dead", heartbeat!.OwnerId); // владение перешло
    }

    [Fact]
    public void Three_unclean_starts_recommend_safe_mode()
    {
        using var service = NewService();

        for (var i = 0; i < RecoveryStateStore.SafeModeThreshold - 1; i++)
        {
            RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);
        }

        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("dead", 999_999, "exe", DateTime.UtcNow, DateTime.UtcNow));

        var assessment = service.AssessStartupAndBeginTracking();

        Assert.True(assessment.SafeMode);
        Assert.Equal(RecoveryDialogKind.SafeMode, assessment.Dialog);
        Assert.Equal(RecoveryStateStore.SafeModeThreshold, assessment.UncleanStreak);
    }

    [Fact]
    public void Second_instance_alive_does_not_take_ownership_nor_touch_heartbeat()
    {
        // Предыдущий heartbeat принадлежит ЖИВОМУ процессу (мы сами).
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("live-owner", Environment.ProcessId,
                Environment.ProcessPath ?? string.Empty,
                ProcessStartUtc(), DateTime.UtcNow));
        var before = File.ReadAllText(HeartbeatPath);

        using var service = NewService();
        var assessment = service.AssessStartupAndBeginTracking();

        Assert.Equal(HeartbeatHealth.AnotherInstanceAlive, assessment.Health);
        Assert.Equal(RecoveryDialogKind.None, assessment.Dialog);
        Assert.False(service.OwnsHeartbeat);

        // Чужой heartbeat не перезаписан.
        Assert.Equal(before, File.ReadAllText(HeartbeatPath));
    }

    // ================== RecoveryService: штатный выход ==================

    [Fact]
    public void Mark_clean_exit_sets_flag_and_resets_streak()
    {
        RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);

        using var service = NewService();
        service.AssessStartupAndBeginTracking();
        service.MarkCleanExit();

        Assert.True(HeartbeatStore.Load(HeartbeatPath)!.CleanExit);
        Assert.Equal(0, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);
    }

    [Fact]
    public void Mark_clean_exit_is_idempotent()
    {
        using var service = NewService();
        service.AssessStartupAndBeginTracking();

        service.MarkCleanExit();
        service.MarkCleanExit(); // повторно — без исключений и изменений

        Assert.True(HeartbeatStore.Load(HeartbeatPath)!.CleanExit);
    }

    [Fact]
    public void Non_owner_clean_exit_does_not_touch_foreign_heartbeat_or_streak()
    {
        // "Живой" предыдущий владелец — этот процесс, но владение не наше.
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("foreign", Environment.ProcessId,
                Environment.ProcessPath ?? string.Empty,
                ProcessStartUtc(), DateTime.UtcNow));
        RecoveryStateStore.RegisterUncleanStart(RecoveryPath, DateTime.UtcNow);

        using var service = NewService();
        service.AssessStartupAndBeginTracking(); // ownership не берём
        service.MarkCleanExit();

        // Чужой heartbeat не помечен CleanExit, чужой streak не сброшен.
        Assert.False(HeartbeatStore.Load(HeartbeatPath)!.CleanExit);
        Assert.Equal(1, RecoveryStateStore.Load(RecoveryPath).ConsecutiveUncleanStarts);
    }

    [Fact]
    public void Assess_never_throws_even_with_unwritable_paths()
    {
        // Недопустимый путь к heartbeat: recovery деградирует, не бросает.
        var service = new RecoveryService(
            "C:\\bad\0path\\heartbeat.json",
            "C:\\bad\0path\\recovery.json",
            "C:\\bad\0path\\session.json");

        var assessment = service.AssessStartupAndBeginTracking();

        Assert.NotNull(assessment); // безопасная деградация
        service.Dispose();
    }

    [Fact]
    public void Session_presence_drives_restore_dialog_decision()
    {
        WriteSession();
        HeartbeatStore.BeginOwnership(HeartbeatPath,
            HeartbeatStore.Create("dead", 999_999, "exe", DateTime.UtcNow, DateTime.UtcNow));

        using var service = NewService();
        var assessment = service.AssessStartupAndBeginTracking();

        Assert.True(assessment.HasSession);
        Assert.Equal(RecoveryDialogKind.SessionRestore, assessment.Dialog);
    }

    [Fact]
    public void Disposing_service_stops_tracking_and_prevents_errors()
    {
        var service = NewService();
        service.AssessStartupAndBeginTracking();

        service.Dispose();
        service.Dispose(); // повторный Dispose безопасен
    }

    private static DateTime ProcessStartUtc()
    {
        try
        {
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            return process.StartTime.ToUniversalTime();
        }
        catch (Exception)
        {
            return DateTime.UtcNow;
        }
    }
}
