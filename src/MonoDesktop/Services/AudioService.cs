using System;
using MonoDesktop.Core;
using MonoDesktop.Platform;

namespace MonoDesktop.Services;

/// <summary>Снимок состояния звука.</summary>
public sealed record AudioState(int VolumePercent, bool IsMuted);

/// <summary>
/// Громкость системы через WASAPI (COM IAudioEndpointVolume).
/// Все вызовы открывают короткую COM-сессию и безопасно гасят исключения —
/// недоступное аудио не должно ронять панель задач.
/// </summary>
public sealed class AudioService
{
    /// <summary>Текущая громкость (0..100) и mute. При ошибке — 50%, не mute.</summary>
    public AudioState GetState()
    {
        try
        {
            using var session = AudioInterop.OpenDefaultEndpointSession();
            session.Endpoint.GetMasterVolumeLevelScalar(out var level);

            var percent = TrayIndicators.NormalizePercent((int)Math.Round(level * 100));
            session.Endpoint.GetMute(out var muteRaw);

            return new AudioState(
                percent,
                muteRaw != 0);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return new AudioState(50, IsMuted: false);
        }
    }

    /// <summary>Установить громкость 0..100.</summary>
    public void SetVolumePercent(int percent)
    {
        try
        {
            using var session = AudioInterop.OpenDefaultEndpointSession();
            session.Endpoint.SetMasterVolumeLevelScalar(
                TrayIndicators.NormalizePercent(percent) / 100f, IntPtr.Zero);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Аудио недоступно — молча игнорируем, UI покажет прежнее состояние.
        }
    }

    /// <summary>Включить/выключить звук.</summary>
    public void SetMuted(bool muted)
    {
        try
        {
            using var session = AudioInterop.OpenDefaultEndpointSession();
            session.Endpoint.SetMute(muted ? 1 : 0, IntPtr.Zero);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }
    }
}
