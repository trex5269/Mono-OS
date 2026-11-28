using MonoDesktop.Core;
using Xunit;

namespace MonoDesktop.Tests;

/// <summary>MonoDataPaths: единая точка путей данных Mono (Stage 8.4.1).</summary>
public sealed class MonoDataPathsTests
{
    [Fact]
    public void Paths_are_derived_from_root()
    {
        var paths = new MonoDataPaths(@"C:\Temp\mono-test");

        Assert.Equal(@"C:\Temp\mono-test\settings.json", paths.SettingsFile);
        Assert.Equal(@"C:\Temp\mono-test\pinned.json", paths.PinnedFile);
        Assert.Equal(@"C:\Temp\mono-test\appcatalog.json", paths.AppCatalogFile);
        Assert.Equal(@"C:\Temp\mono-test\icons", paths.IconsDirectory);
        Assert.Equal(@"C:\Temp\mono-test\logs", paths.LogsDirectory);
        Assert.Equal(@"C:\Temp\mono-test\backups", paths.BackupsDirectory);
    }

    [Fact]
    public void Default_root_is_local_app_data_monoos()
        => Assert.EndsWith(
            System.IO.Path.Combine("MonoOS", string.Empty).TrimEnd(System.IO.Path.DirectorySeparatorChar),
            MonoDataPaths.Default.Root,
            StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Default_files_live_under_default_root()
    {
        var root = MonoDataPaths.Default.Root;

        Assert.StartsWith(root, MonoDataPaths.Default.SettingsFile, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(root, MonoDataPaths.Default.PinnedFile, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(root, MonoDataPaths.Default.AppCatalogFile, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(root, MonoDataPaths.Default.IconsDirectory, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Legacy_crash_log_keeps_temp_location()
        => Assert.EndsWith("mono_crash.log", MonoDataPaths.Default.LegacyCrashLog);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null!)]
    public void Empty_root_is_rejected(string? root)
        => Assert.ThrowsAny<ArgumentException>(() => new MonoDataPaths(root!));
}
