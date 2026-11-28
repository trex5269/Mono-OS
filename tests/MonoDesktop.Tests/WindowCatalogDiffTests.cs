using MonoDesktop.Core;

namespace MonoDesktop.Tests;

public class WindowCatalogDiffTests
{
    private static WindowInfo W(long hwnd, string title)
        => new(new IntPtr(hwnd), title, "notepad", "notepad",
               @"C:\Windows
otepad.exe",
               System.IO.Path.Combine(
                   System.IO.Path.GetTempPath(),
                   "mono_icons", "notepad_" + hwnd + ".png"));

    [Fact]
    public void Added_windows_are_detected()
    {
        var current = new List<WindowInfo> { W(1, "A") };
        var next = new List<WindowInfo> { W(1, "A"), W(2, "B") };

        var diff = WindowCatalogDiff.Diff(current, next);

        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Updated);
        Assert.Single(diff.Added);
        Assert.Equal(2, diff.Added[0].Key);
    }

    [Fact]
    public void Removed_windows_are_detected()
    {
        var current = new List<WindowInfo> { W(1, "A"), W(2, "B") };
        var next = new List<WindowInfo> { W(1, "A") };

        var diff = WindowCatalogDiff.Diff(current, next);

        Assert.Empty(diff.Added);
        Assert.Empty(diff.Updated);
        Assert.Single(diff.Removed);
        Assert.Equal(2, diff.Removed[0].Key);
    }

    [Fact]
    public void Title_change_is_update()
    {
        var current = new List<WindowInfo> { W(1, "Безымянный") };
        var next = new List<WindowInfo> { W(1, "Файл — Блокнот") };

        var diff = WindowCatalogDiff.Diff(current, next);

        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Single(diff.Updated);
        Assert.Equal("Файл — Блокнот", diff.Updated[0].Title);
    }

    [Fact]
    public void Same_snapshot_means_no_changes()
    {
        var snapshot = new List<WindowInfo> { W(1, "A"), W(2, "B") };

        var diff = WindowCatalogDiff.Diff(snapshot, snapshot.ToList());

        Assert.Empty(diff.Added);
        Assert.Empty(diff.Removed);
        Assert.Empty(diff.Updated);
    }

    [Fact]
    public void Hwnd_key_survives()
    {
        var info = W(777, "X");
        Assert.Equal(777, info.Key);
    }
}
