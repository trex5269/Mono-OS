using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using MonoDesktop.Core;
using Windows.Management.Deployment;

namespace MonoDesktop.Platform;

public enum AppLaunchKind
{
    Msix,
    Shell,
}

/// <summary>Найденное приложение: как запускается (MSIX AUMID или .lnk) и его иконка.</summary>
public sealed record DiscoveredApp(
    string Id,
    string Name,
    AppLaunchKind Kind,
    string Target,
    byte[]? IconPng);

/// <summary>
/// Обнаружение установленных приложений: MSIX (PackageManager) + классические
/// (.lnk из двух папок «Пуск», разрешение цели через IShellLink).
/// Иконки собираются сразу (PNG-байты) для кэша.
/// </summary>
public static class AppDiscovery
{
    public static async Task<List<DiscoveredApp>> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        var apps = new List<DiscoveredApp>();

        apps.AddRange(await DiscoverMsixAsync(cancellationToken));
        apps.AddRange(DiscoverStartMenuApps(cancellationToken));

        return apps;
    }

    // ================== MSIX / Store ==================

    private static async Task<List<DiscoveredApp>> DiscoverMsixAsync(CancellationToken cancellationToken)
    {
        var result = new List<DiscoveredApp>();

        try
        {
            var userSid = WindowsIdentity.GetCurrent().User?.Value
                ?? throw new InvalidOperationException("Не удалось определить SID пользователя.");

            var packageManager = new PackageManager();
            var packages = packageManager.FindPackagesForUser(userSid);

            foreach (var package in packages)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var entries = await package.GetAppListEntriesAsync();
                    foreach (var entry in entries)
                    {
                        var name = entry.DisplayInfo.DisplayName;
                        if (string.IsNullOrWhiteSpace(name))
                        {
                            continue;
                        }

                        byte[]? iconPng = null;
                        try
                        {
                            var logo = entry.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64));
                            using var stream = await logo.OpenReadAsync();
                            using var memory = new MemoryStream();
                            var bytes = new byte[stream.Size];
                            using var dataReader = new Windows.Storage.Streams.DataReader(stream);
                            var loaded = await dataReader.LoadAsync((uint)stream.Size);
                            dataReader.ReadBytes(bytes);
                            memory.Write(bytes, 0, (int)loaded);
                            var png = memory.ToArray();

                            // Логотипы пакетов бывают JPG/SVG — XAML Image их
                            // асинхронная декодировка падает stowed-исключением.
                            // Оставляем только настоящие PNG (сигнатура ‰PNG).
                            if (png.Length > 8
                                && png[0] == 0x89 && png[1] == 0x50
                                && png[2] == 0x4E && png[3] == 0x47)
                            {
                                iconPng = png;
                            }
                        }
                        catch
                        {
                            // Без логотипа — UI покажет моно-чип.
                        }

                        result.Add(new DiscoveredApp(
                            entry.AppUserModelId,
                            name,
                            AppLaunchKind.Msix,
                            entry.AppUserModelId,
                            iconPng));
                    }
                }
                catch
                {
                    // Пакеты без app-entries (фреймворки/ресурсы) пропускаем.
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[AppDiscovery] MSIX failed: {ex.Message}");
        }

        return result;
    }

    // ================== Классические (.lnk из «Пуск») ==================

    private static List<DiscoveredApp> DiscoverStartMenuApps(CancellationToken cancellationToken)
    {
        var result = new List<DiscoveredApp>();

        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        };

        var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                continue;
            }

            foreach (var lnkPath in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    var name = Path.GetFileNameWithoutExtension(lnkPath);
                    if (string.IsNullOrWhiteSpace(name) || seenTargets.Contains(name))
                    {
                        continue;
                    }

                    var target = ShellLinkInterop.ResolveTarget(lnkPath);
                    // Ярлык обязан вести на существующий файл (не папку):
                    // отсекает битые/недоступные ярлыки («Недоступен: …»).
                    if (string.IsNullOrWhiteSpace(target)
                        || Directory.Exists(target)
                        || !File.Exists(target))
                    {
                        continue;
                    }

                    seenTargets.Add(name);
                    result.Add(new DiscoveredApp(
                        lnkPath,
                        name,
                        AppLaunchKind.Shell,
                        lnkPath,
                        IconCache.ExtractIconPngFromShell(lnkPath)));
                }
                catch
                {
                    // Битый/непознаваемый ярлык пропускаем.
                }
            }
        }

        return result;
    }
}

/// <summary>Извлечение иконок (HICON → PNG) + файловый кэш.</summary>
public sealed class IconCache
{
    private readonly string _cacheDirectory;

    public IconCache()
    {
        // Единая точка путей данных Mono (Stage 8.4).
        _cacheDirectory = MonoDataPaths.Default.IconsDirectory;
        Directory.CreateDirectory(_cacheDirectory);
    }

    /// <summary>Сохраняет PNG под ключом и возвращает путь к файлу.
    /// Некорректные байты (не PNG-сигнатура) отклоняются → null.</summary>
    public string? Save(byte[]? png, string key)
    {
        if (png is null || png.Length <= 8
            || png[0] != 0x89 || png[1] != 0x50
            || png[2] != 0x4E || png[3] != 0x47)
        {
            return null;
        }

        var file = Path.Combine(_cacheDirectory, IconKey.FileName(key));
        if (!File.Exists(file))
        {
            File.WriteAllBytes(file, png);
        }

        return file;
    }

    /// <summary>
    /// PNG-иконка exe-файла: дисковый кэш по ключу пути, извлечение при
    /// первом обращении (SHGetFileInfo). null — извлечь не удалось.
    /// </summary>
    public string? GetPathForExe(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return null;
        }

        // Ключ — через IconKey: то же правило, что и в TryGetPath (Stage 12.1).
        var file = Path.Combine(_cacheDirectory, IconKey.FileName(exePath));

        if (!File.Exists(file))
        {
            var png = ExtractIconPngFromShell(exePath);
            if (png is null)
            {
                return null;
            }

            File.WriteAllBytes(file, png);
        }

        return file;
    }

    /// <summary>Путь к закэшированной иконке по ключу, если файл существует.</summary>
    public string? TryGetPath(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        // То же правило ключа, что и при записи (Stage 12.1): раньше здесь
        // не делался lower, из-за чего иконки закреплений не находились.
        var file = Path.Combine(_cacheDirectory, IconKey.FileName(key));
        return File.Exists(file) ? file : null;
    }

    /// <summary>Извлекает иконку из exe/lnk (SHGetFileInfo) как PNG-байты.</summary>
    public static byte[]? ExtractIconPngFromShell(string shellPath)
    {
        const uint SHGFI_ICON = 0x000000100;
        const uint SHGFI_LARGEICON = 0x000000000;

        try
        {
            var info = new SHFILEINFOW();
            var result = SHGetFileInfo(
                shellPath, FILE_ATTRIBUTE_NORMAL, ref info,
                (uint)Marshal.SizeOf<SHFILEINFOW>(),
                SHGFI_ICON | SHGFI_LARGEICON);

            if (result == 0 || info.hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                using var icon = System.Drawing.Icon.FromHandle(info.hIcon);
                using var bitmap = icon.ToBitmap();
                using var memory = new MemoryStream();
                bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
                return memory.ToArray();
            }
            finally
            {
                _ = DestroyIcon(info.hIcon);
            }
        }
        catch
        {
            return null;
        }
    }

    // ================== Win32 ==================

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFOW
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string path, uint fileAttributes, ref SHFILEINFOW info,
        uint sizeOfInfo, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private const uint FILE_ATTRIBUTE_NORMAL = 0x00000080;
}
