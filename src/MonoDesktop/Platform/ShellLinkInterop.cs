using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MonoDesktop.Platform;

/// <summary>WIN32_FIND_DATAW для IShellLink.GetPath.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct WIN32_FIND_DATAW
{
    public uint dwFileAttributes;
    public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime;
    public System.Runtime.InteropServices.ComTypes.FILETIME ftLastAccessTime;
    public System.Runtime.InteropServices.ComTypes.FILETIME ftLastWriteTime;
    public uint nFileSizeHigh;
    public uint nFileSizeLow;
    public uint dwReserved0;
    public uint dwReserved1;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string cFileName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
    public string cAlternateFileName;
}

/// <summary>
/// Разрешение .lnk-ярлыков через IShellLinkW/IPersistFile (COM).
/// Только трансляция вызовов, без логики решений.
/// </summary>
public static class ShellLinkInterop
{
    /// <summary>Возвращает цель ярлыка или null (не удалось разрешить).</summary>
    public static string? ResolveTarget(string lnkPath)
    {
        try
        {
            var shellLink = (NativeMethods.IShellLinkW)NativeMethods.CoCreateInstance(
                NativeMethods.ClsidShellLink);

            ((NativeMethods.IPersistFile)shellLink).Load(lnkPath, NativeMethods.STGM_READ);

            var buffer = new StringBuilder(NativeMethods.MAX_PATH);
            var findData = new WIN32_FIND_DATAW();
            shellLink.GetPath(buffer, buffer.Capacity, ref findData, NativeMethods.SLGP_RAWPATH);

            var target = buffer.ToString();
            return target.Length > 0 ? target : null;
        }
        catch
        {
            return null;
        }
    }

    private static class NativeMethods
    {
        public const uint STGM_READ = 0x00000000;
        public const int MAX_PATH = 260;
        public const uint SLGP_RAWPATH = 0x00000004;

        public static readonly Guid ClsidShellLink =
            new("00021401-0000-0000-C000-000000000046");

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        [ClassInterface(ClassInterfaceType.None)]
        public sealed class ShellLinkClass
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        public interface IShellLinkW
        {
            void GetPath(
                [Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile,
                int cch,
                ref WIN32_FIND_DATAW pfd,
                uint fFlags);

            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);

            void GetDescription([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string description);

            void GetWorkingDirectory([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);

            void GetArguments([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);

            [PreserveSig]
            int GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);

            [PreserveSig]
            int GetShowCommand(out int showCommand);
            void SetShowCommand(int showCommand);

            void GetIconLocation([Out][MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int cch, out int iconIndex);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);

            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string relativePath);

            void Resolve(IntPtr hwnd, uint flags);

            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("0000010B-0000-0000-C000-000000000046")]
        public interface IPersistFile
        {
            void GetClassID(out Guid classId);

            [PreserveSig]
            int IsDirty();

            void Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string? fileName, bool remember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
            void GetCurFile([Out][MarshalAs(UnmanagedType.LPWStr)] out string fileName);
        }

        public static object CoCreateInstance(Guid clsid)
        {
            var type = Type.GetTypeFromCLSID(clsid)
                ?? throw new COMException("CLSID not found: " + clsid);
            return Activator.CreateInstance(type)!;
        }
    }
}
