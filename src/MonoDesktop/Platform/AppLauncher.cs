using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MonoDesktop.Platform;

/// <summary>Запуск приложений: MSIX через ActivationManager, классические через shell.</summary>
public static class AppLauncher
{
    /// <summary>Запускает приложение; true — успешно.</summary>
    public static Task<bool> LaunchAsync(string kind, string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        return kind == nameof(AppLaunchKind.Msix)
            ? Task.FromResult(LaunchMsix(target))
            : Task.FromResult(LaunchShell(target));
    }

    private static bool LaunchMsix(string appUserModelId)
    {
        try
        {
            var activationManager = (NativeMethods.IApplicationActivationManager)
                NativeMethods.CoCreateInstance(NativeMethods.ClsidApplicationActivationManager);

            _ = activationManager.ActivateApplication(
                appUserModelId, arguments: string.Empty,
                options: NativeMethods.ACTIVATEOPTIONS_NONE, out var processId);

            System.Diagnostics.Debug.WriteLine($"[AppLauncher] MSIX activated, pid={processId}");
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppLauncher] MSIX failed: {ex.Message}");
            return false;
        }
    }

    private static bool LaunchShell(string target)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(target)
            {
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppLauncher] Shell failed: {ex.Message}");
            return false;
        }
    }

    internal static class NativeMethods
    {
        public const int ACTIVATEOPTIONS_NONE = 0;
        public static readonly Guid ClsidApplicationActivationManager =
            new("45BA127D-10A8-46EA-8AB7-56EA90789D3C");

        public static object CoCreateInstance(Guid clsid)
        {
            var type = Type.GetTypeFromCLSID(clsid)
                ?? throw new COMException("CLSID not found: " + clsid);
            return Activator.CreateInstance(type)!;
        }

        [ComImport]
        [Guid("45BA127D-10A8-46EA-8AB7-56EA90789D3C")]
        [ClassInterface(ClassInterfaceType.None)]
        public sealed class ApplicationActivationManagerClass
        {
        }

        [ComImport]
        [Guid("2e941141-7f97-4756-ba1d-9decde894a3d")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IApplicationActivationManager
        {
            [PreserveSig]
            int ActivateApplication(
                [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string arguments,
                int options,
                out uint processId);

            [PreserveSig]
            int ActivateForFile(
                [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string filePath,
                [MarshalAs(UnmanagedType.LPWStr)] string verb,
                out uint processId);

            [PreserveSig]
            int ActivateForProtocol(
                [MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
                [MarshalAs(UnmanagedType.LPWStr)] string uri,
                out uint processId);
        }
    }
}
