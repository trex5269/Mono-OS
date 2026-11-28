using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using MonoDesktop.Core;

namespace MonoDesktop.Platform;

/// <summary>Идентичность живого процесса.</summary>
/// <param name="Pid">PID.</param>
/// <param name="ExePath">Полный путь к исполняемому файлу (null — недоступен).</param>
/// <param name="StartedUtc">Время старта процесса (null — недоступно).</param>
public sealed record ProcessIdentity(int Pid, string? ExePath, DateTime? StartedUtc);

/// <summary>
/// Проверка «жив ли процесс-владелец heartbeat» (Stage 8.3.1).
/// PID может быть переиспользован Windows, поэтому сравниваем ТРИ признака:
/// PID + полный путь к exe + время старта (с допуском).
/// </summary>
public static class ProcessIdentityInterop
{
    /// <summary>Идентичность процесса; null — процесса нет/недоступен.</summary>
    public static ProcessIdentity? TryGet(int pid)
    {
        if (pid <= 0)
        {
            return null;
        }

        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited)
            {
                return null;
            }

            string? exePath = null;
            try
            {
                exePath = process.MainModule?.FileName;
            }
            catch (Exception)
            {
                // Нет доступа к модулю (другая разрядность/права) — путь неизвестен.
            }

            DateTime? startedUtc = null;
            try
            {
                startedUtc = process.StartTime.ToUniversalTime();
            }
            catch (Exception)
            {
            }

            return new ProcessIdentity(pid, exePath, startedUtc);
        }
        catch (ArgumentException)
        {
            return null; // процесса нет
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Совпадает ли живой процесс с heartbeat-владельцем:
    /// PID есть, путь совпадает (если оба известны), время старта в допуске.
    /// </summary>
    public static bool IsHeartbeatOwnerAlive(HeartbeatDto heartbeat)
    {
        ArgumentNullException.ThrowIfNull(heartbeat);

        var current = TryGet(heartbeat.Pid);
        if (current is null)
        {
            return false;
        }

        // Путь: если оба известны — должны совпадать (case-insensitive).
        if (!string.IsNullOrWhiteSpace(heartbeat.ExePath) && current.ExePath is not null)
        {
            if (!PathsEqual(heartbeat.ExePath, current.ExePath))
            {
                return false; // PID переиспользован другим исполняемым файлом
            }
        }

        // Время старта: расхождение не больше допуска.
        if (current.StartedUtc is { } actualStart
            && DateTime.TryParse(heartbeat.StartedUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var expectedStart))
        {
            var delta = Math.Abs((actualStart - expectedStart.ToUniversalTime()).TotalSeconds);
            if (delta > HeartbeatStore.StartTimeToleranceSeconds)
            {
                return false; // PID переиспользован новым процессом
            }
        }

        return true;
    }

    private static bool PathsEqual(string left, string right)
    {
        try
        {
            return string.Equals(
                Path.GetFullPath(left), Path.GetFullPath(right),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        }
    }
}
