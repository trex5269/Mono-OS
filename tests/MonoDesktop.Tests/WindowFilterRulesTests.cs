using MonoDesktop.Core;

namespace MonoDesktop.Tests;

public class WindowFilterRulesTests
{
    private const string OwnProcess = "MonoDesktop";

    private static WindowCandidate Candidate(
        string title = "Блокнот",
        string processName = "notepad",
        string className = "Notepad",
        bool isVisible = true,
        bool isCloaked = false,
        bool isToolWindow = false,
        bool isAppWindow = false)
        => new(42, title, processName, className, @"C:\Windows
otepad.exe",
               isVisible, isCloaked, isToolWindow, isAppWindow);

    [Fact]
    public void Normal_window_is_shown()
    {
        Assert.True(WindowFilterRules.ShouldShow(Candidate(), OwnProcess));
    }

    [Fact]
    public void Invisible_window_is_hidden()
        => Assert.False(WindowFilterRules.ShouldShow(
            Candidate(isVisible: false), OwnProcess));

    [Fact]
    public void Cloaked_uwp_is_hidden()
        => Assert.False(WindowFilterRules.ShouldShow(
            Candidate(className: "ApplicationFrameWindow", isCloaked: true), OwnProcess));

    [Fact]
    public void Tool_window_without_app_flag_is_hidden()
        => Assert.False(WindowFilterRules.ShouldShow(
            Candidate(isToolWindow: true), OwnProcess));

    [Fact]
    public void Tool_window_with_app_flag_is_shown()
        => Assert.True(WindowFilterRules.ShouldShow(
            Candidate(isToolWindow: true, isAppWindow: true), OwnProcess));

    [Fact]
    public void Empty_title_is_hidden()
        => Assert.False(WindowFilterRules.ShouldShow(
            Candidate(title: "   "), OwnProcess));

    [Fact]
    public void Own_process_windows_are_hidden()
        => Assert.False(WindowFilterRules.ShouldShow(
            Candidate(
                title: "Mono OS",
                processName: OwnProcess,
                className: "WinUIDesktopWin32WindowClass"),
            OwnProcess));

    [Theory]
    [InlineData("Windows.UI.Core.CoreWindow")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("XamlExplorerHostIsolatedWindow")]
    public void System_service_surfaces_are_hidden(string className)
        => Assert.False(WindowFilterRules.ShouldShow(
            Candidate(className: className), OwnProcess));

    [Fact]
    public void Uwp_app_frame_window_is_shown()
        => Assert.True(WindowFilterRules.ShouldShow(
            Candidate(title: "Параметры", className: "ApplicationFrameWindow",
                processName: "SystemSettings"), OwnProcess));
}
