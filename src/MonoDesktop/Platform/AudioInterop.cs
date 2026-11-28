using System;
using System.Runtime.InteropServices;

namespace MonoDesktop.Platform;

/// <summary>
/// Win32/COM interop громкости звука (WASAPI, IAudioEndpointVolume).
/// Только чтение/установка основной громкости и mute устройства вывода
/// по умолчанию; без колбэков — состояние опрашивается по таймеру.
/// </summary>
internal static class AudioInterop
{
    private const int ClsCtxAll = 0x17;          // INPROC_SERVER|INPROC_HANDLER|LOCAL_SERVER|REMOTE_SERVER
    private const int ERender = 0;               // устройства вывода
    private const int EMultimedia = 1;           // роль по умолчанию

    private static readonly Guid IidIAudioEndpointVolume =
        new("5CDF2C82-841E-4546-9722-0CF74078229A");

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private sealed class MMDeviceEnumeratorComObject
    {
    }

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        // Слот 1 vtable — не вызывается, объявлен для порядка.
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
            [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport]
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        // Слоты 1–2: колбэки изменений — не используются.
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);

        int GetChannelCount(out int channelCount);

        int SetMasterVolumeLevel(float levelDb, IntPtr eventContext);
        int SetMasterVolumeLevelScalar(float level, IntPtr eventContext);
        int GetMasterVolumeLevel(out float levelDb);
        int GetMasterVolumeLevelScalar(out float level);

        int SetChannelVolumeLevel(int channel, float levelDb, IntPtr eventContext);
        int SetChannelVolumeLevelScalar(int channel, float level, IntPtr eventContext);
        int GetChannelVolumeLevel(int channel, out float levelDb);
        int GetChannelVolumeLevelScalar(int channel, out float level);

        int SetMute(int isMuted, IntPtr eventContext);
        int GetMute(out int isMuted);
    }

    /// <summary>Сессия с активным endpoint-ом: закрывает все COM-ссылки.</summary>
    internal sealed class EndpointSession : IDisposable
    {
        internal IAudioEndpointVolume Endpoint { get; }

        private readonly IMMDeviceEnumerator _enumerator;
        private readonly IMMDevice _device;
        private bool _disposed;

        internal EndpointSession(
            IMMDeviceEnumerator enumerator,
            IMMDevice device,
            IAudioEndpointVolume endpoint)
        {
            _enumerator = enumerator;
            _device = device;
            Endpoint = endpoint;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            TryRelease(Endpoint);
            TryRelease(_device);
            TryRelease(_enumerator);
        }

        private static void TryRelease(object comObject)
        {
            try
            {
                _ = Marshal.FinalReleaseComObject(comObject);
            }
            catch (ArgumentException)
            {
                // Уже освобождён — не критично.
            }
        }
    }

    /// <summary>Открывает сессию с устройством вывода по умолчанию.</summary>
    internal static EndpointSession OpenDefaultEndpointSession()
    {
        var enumerator = (IMMDeviceEnumerator)(object)new MMDeviceEnumeratorComObject();
        try
        {
            enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out var device);
            try
            {
                var iid = IidIAudioEndpointVolume;
                device.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out var endpointObject);

                return new EndpointSession(
                    enumerator, device, (IAudioEndpointVolume)endpointObject);
            }
            catch
            {
                TryReleaseInternal(device);
                throw;
            }
        }
        catch
        {
            TryReleaseInternal(enumerator);
            throw;
        }
    }

    private static void TryReleaseInternal(object comObject)
    {
        try
        {
            _ = Marshal.FinalReleaseComObject(comObject);
        }
        catch (ArgumentException)
        {
        }
    }
}
