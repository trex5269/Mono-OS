using MonoDesktop.Core;

namespace MonoDesktop.Tests;

/// <summary>Zip Slip: небезопасные пути записей архивов обязаны блокироваться.</summary>
public class SafePathValidatorTests
{
    private const string Target = @"C:\extract\here";

    [Theory]
    [InlineData("../../../../Windows/System32/evil.exe")]
    [InlineData("../evil.txt")]
    [InlineData("..\\..\\evil.txt")]
    [InlineData("good/../../../evil.txt")]
    public void Parent_traversal_is_blocked(string entryPath)
    {
        Assert.False(SafePathValidator.IsEntryPathSafe(entryPath, Target));
    }

    [Theory]
    [InlineData(@"C:\Windows\evil.exe")]
    [InlineData("C:evil.txt")]
    [InlineData("/absolute/evil.txt")]
    [InlineData("\\\\server\\share\\evil.txt")]
    public void Absolute_and_drive_paths_are_blocked(string entryPath)
    {
        Assert.False(SafePathValidator.IsEntryPathSafe(entryPath, Target));
    }

    [Theory]
    [InlineData("docs/readme.txt")]
    [InlineData("docs/sub/file.zip")]
    [InlineData("image.png")]
    [InlineData("folder/subfolder/")]
    public void Normal_relative_paths_are_allowed(string entryPath)
    {
        Assert.True(SafePathValidator.IsEntryPathSafe(entryPath, Target));
    }

    [Fact]
    public void Safe_target_resolves_under_target_directory()
    {
        var result = SafePathValidator.GetSafeTargetPath("docs/readme.txt", Target);
        Assert.NotNull(result);
        Assert.StartsWith(@"C:\extract\here", result, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("readme.txt", result, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unsafe_entry_returns_null_target()
    {
        Assert.Null(SafePathValidator.GetSafeTargetPath("../evil.txt", Target));
    }

    [Fact]
    public void Entry_resolving_to_target_root_is_harmless_but_stays_inside()
    {
        // «./» схлопывается в саму целевую папку — не побег, безвреден.
        Assert.True(SafePathValidator.IsEntryPathSafe("./", Target));
    }

    [Fact]
    public void Sibling_prefix_folder_cannot_be_written()
    {
        // Префикс-атака: target «here», запись «hereevil/...» — вне цели.
        var result = SafePathValidator.GetSafeTargetPath(
            "../hereevil/evil.txt", @"C:\extract\here");
        Assert.Null(result);
    }
}
