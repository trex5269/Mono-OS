using MonoDesktop.Models;
using MonoDesktop.Services;

namespace MonoDesktop.Tests;

/// <summary>
/// Смок-совместимость: тестовый проект ссылается на WinExe MonoDesktop.
/// Если этот тест компилируется и проходит — Plan B (MonoDesktop.Core) не нужен.
/// </summary>
public class CompatibilitySmokeTests
{
    [Fact]
    public void ThemeService_TypeIsResolvable()
    {
        var service = new ThemeService();
        Assert.Equal(Theme.Default, service.CurrentTheme);
    }

    [Fact]
    public void MonoDesktop_AssemblyLoads()
    {
        var asm = typeof(ThemeService).Assembly;
        Assert.Contains("MonoDesktop", asm.GetName().Name);
    }
}
