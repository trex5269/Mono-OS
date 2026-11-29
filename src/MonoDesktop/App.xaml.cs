using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using System.IO;
using MonoDesktop.MonoFiles.ViewModels;
using MonoDesktop.MonoFiles.Services;
using MonoDesktop.MonoFiles.Archives;
using MonoDesktop.Models;
using MonoDesktop.Services;
using MonoDesktop.ViewModels;

namespace MonoDesktop;

public partial class App : Application
{
    /// <summary>
    /// ЕДИНСТВЕННАЯ точка доступа к DI-контейнеру Mono OS.
    /// Все компоненты получают зависимости только отсюда — прямое создание
    /// контейнеров или сервисов в других местах запрещено.
    /// </summary>
    public static IServiceProvider Services { get; private set; } = null!;

    private ShellWindow? _shellWindow;

    public App()
    {
        InitializeComponent();
        Services = BuildServices();

        AttachDiagnostics();
    }

    /// <summary>Временная диагностика падений лаунчера (Stage 6.2): файл-лог в %TEMP%.</summary>
    private void AttachDiagnostics()
    {
        var logPath = Core.MonoDataPaths.Default.LegacyCrashLog;
        var log = (string line) =>
        {
            try
            {
                File.AppendAllText(logPath,
                    DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + Environment.NewLine);
            }
            catch { /* диагностика не должна ронять приложение */ }
        };

        this.DebugSettings.BindingFailed += (_, e) =>
            log($"[BindingFailed] {e.Message}");

        this.UnhandledException += (_, e) =>
        {
            log($"[Unhandled] {e.Message}");
            log($"[Unhandled-ST] {e.Exception?.StackTrace}");

            // Постоянный crash-отчёт (Stage 8.3.3): запись не бросает.
            Core.CrashReportStore.Write(
                Core.MonoDataPaths.Default.LogsDirectory,
                Core.CrashReportKind.UnhandledXaml,
                e.Message, e.Exception?.StackTrace,
                typeof(App).Assembly.GetName().Version?.ToString() ?? "0.1.0");

            e.Handled = false;
        };

        // AppDomain/TaskScheduler: логируем отчётом, никогда не роняем повторно.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            try
            {
                Core.CrashReportStore.Write(
                    Core.MonoDataPaths.Default.LogsDirectory,
                    Core.CrashReportKind.UnhandledAppDomain,
                    (e.ExceptionObject as Exception)?.Message ?? "unknown",
                    (e.ExceptionObject as Exception)?.StackTrace,
                    typeof(App).Assembly.GetName().Version?.ToString() ?? "0.1.0");
            }
            catch
            {
                // Обработчик аварии не должен падать сам.
            }
        };

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            try
            {
                Core.CrashReportStore.Write(
                    Core.MonoDataPaths.Default.LogsDirectory,
                    Core.CrashReportKind.UnobservedTask,
                    e.Exception.Message, e.Exception.StackTrace,
                    typeof(App).Assembly.GetName().Version?.ToString() ?? "0.1.0");
                e.SetObserved();
            }
            catch
            {
            }
        };

        log("=== app start ===");
    }

    private static IServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        // Сервисы (синглтоны на всё приложение)
        services.AddSingleton<ThemeService>(_ => new ThemeService());
        services.AddSingleton<MonoSettingsService>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<ClockService>();
        services.AddSingleton<SystemInfoService>();
        services.AddSingleton<FileOperationsService>();
        services.AddSingleton<WindowMonitorService>();
        services.AddSingleton<WindowActionsService>();
        services.AddSingleton<DockService>();
        services.AddSingleton<AudioService>();
        services.AddSingleton<NetworkStatusService>();
        services.AddSingleton<DataRecoveryService>();
        services.AddSingleton<SessionStateService>();
        services.AddSingleton<RecoveryService>();

        services.AddSingleton<AppLibraryService>();
        services.AddSingleton<AppLibraryViewModel>();
        services.AddSingleton<MonoFiles.ViewModels.SwitcherViewModel>();

        // Mono Files
        services.AddSingleton<FilesViewModel>();
        services.AddSingleton<ZipAdapter>();
        services.AddSingleton<TarAdapter>();
        services.AddSingleton(SharpCompressAdapter.Rar);
        services.AddSingleton(SharpCompressAdapter.SevenZip);
        services.AddSingleton<ArchiveService>();

        // ViewModels
        services.AddSingleton<DesktopViewModel>();
        services.AddSingleton<TaskbarViewModel>();
        services.AddSingleton<ClockWidgetViewModel>();
        services.AddSingleton<AboutViewModel>();

        // Встроенные приложения Mono (Stage 9.2+)
        services.AddSingleton<MonoFiles.ViewModels.CalculatorViewModel>();
        services.AddSingleton<MonoFiles.ViewModels.NotesViewModel>();
        services.AddSingleton<MonoFiles.ViewModels.BrowserViewModel>();

        // Системные панели (Stage 9.5)
        services.AddSingleton<QuickSettingsViewModel>();

        // Сессия встроенных приложений: док/свитчер/шапка (Stage 10.1)
        services.AddSingleton<Core.MonoAppSession>();

        return services.BuildServiceProvider();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (_shellWindow is null)
        {
            _shellWindow = new ShellWindow();
        }

        _shellWindow.Activate();
    }
}
