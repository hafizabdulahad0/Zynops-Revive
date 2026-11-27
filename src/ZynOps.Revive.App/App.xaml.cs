using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using ZynOps.Revive.App.Services;
using ZynOps.Revive.App.ViewModels;
using ZynOps.Revive.CleanupEngine;
using ZynOps.Revive.Core.Enums;
using ZynOps.Revive.Core.Interfaces;
using ZynOps.Revive.HardwareDetection;
using ZynOps.Revive.Infrastructure.Logging;
using ZynOps.Revive.Infrastructure.Persistence;
using ZynOps.Revive.Infrastructure.Security;
using ZynOps.Revive.OptimizationEngine;
using ZynOps.Revive.ProcessManager;
using ZynOps.Revive.RecoveryEngine;
using ZynOps.Revive.RepairEngine;
using ZynOps.Revive.SecurityEngine;
using ZynOps.Revive.ServiceManager;
using ZynOps.Revive.StartupManager;
using ZynOps.Revive.SystemScanner;
using ZynOps.Revive.UpdateManager;

namespace ZynOps.Revive.App;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZynOpsRevive",
            "logs");
        Directory.CreateDirectory(logDir);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                Path.Combine(logDir, "revive-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14)
            .CreateLogger();

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Unhandled UI exception");
            MessageBox.Show(
                $"An unexpected error occurred:\n{args.Exception.Message}",
                "ZynOps Revive",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        var db = _serviceProvider.GetRequiredService<IDatabaseService>();
        await db.InitializeAsync();

        var savedTheme = await db.GetSettingAsync("AppTheme");
        if (Enum.TryParse<AppTheme>(savedTheme, out var theme))
            _serviceProvider.GetRequiredService<ThemeService>().ApplyTheme(theme);

        var audit = _serviceProvider.GetRequiredService<IAuditLogger>();
        await audit.LogOperationAsync("App", "Startup", "ZynOps Revive launched", "Success");

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();

        var dashboardVm = _serviceProvider.GetRequiredService<DashboardViewModel>();
        await dashboardVm.InitializeAsync();

        var screenshotIdx = Array.IndexOf(e.Args, "--screenshot");
        if (screenshotIdx >= 0 && screenshotIdx + 1 < e.Args.Length)
        {
            await CaptureScreenshotsAsync(mainWindow, _serviceProvider, e.Args[screenshotIdx + 1]);
            Shutdown();
        }
    }

    private static async Task CaptureScreenshotsAsync(MainWindow window, IServiceProvider sp, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var mainVm = sp.GetRequiredService<MainViewModel>();

        async Task SaveCurrentAsync(string fileName)
        {
            await Task.Delay(350);
            window.UpdateLayout();
            var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
            int w = (int)Math.Round(window.ActualWidth * dpi.DpiScaleX);
            int h = (int)Math.Round(window.ActualHeight * dpi.DpiScaleY);
            if (w <= 0 || h <= 0) return;

            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(w, h, dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(window);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            await using var fs = File.Create(Path.Combine(outDir, fileName));
            encoder.Save(fs);
        }

        // 1. Dashboard Dark
        await SaveCurrentAsync("dashboard-dark.png");

        // 2. Scanner
        mainVm.SelectedNavItem = mainVm.NavigationItems.First(n => n.Page == NavigationPage.Scanner);
        await SaveCurrentAsync("scanner-dark.png");

        // 3. Optimization & Win11 Compatibility
        mainVm.SelectedNavItem = mainVm.NavigationItems.First(n => n.Page == NavigationPage.Optimization);
        await Task.Delay(1200);
        await SaveCurrentAsync("optimization-dark.png");

        // 4. Dashboard Light Mode
        mainVm.SelectedNavItem = mainVm.NavigationItems.First(n => n.Page == NavigationPage.Dashboard);
        await mainVm.ToggleThemeCommand.ExecuteAsync(null);
        await SaveCurrentAsync("dashboard-light.png");

        // Restore Dark Mode default
        await mainVm.ToggleThemeCommand.ExecuteAsync(null);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.AddSerilog(dispose: true);
        });

        services.AddSingleton<ThemeService>();
        services.AddSingleton<SqliteDatabaseService>();
        services.AddSingleton<IDatabaseService>(sp => sp.GetRequiredService<SqliteDatabaseService>());
        services.AddSingleton<IAuditLogger, AuditLoggerService>();
        services.AddSingleton<IElevationService, WindowsElevationService>();

        // Domain Engines
        services.AddSingleton<IHardwareDetector, WindowsHardwareDetector>();
        services.AddSingleton<IQuickSystemOverviewProvider, QuickSystemOverviewProvider>();
        services.AddSingleton<ISystemScanner, WindowsSystemScanner>();
        services.AddSingleton<ICleanupEngine, WindowsCleanupEngine>();
        services.AddSingleton<IStartupManager, WindowsStartupManager>();
        services.AddSingleton<IApplicationManager, WindowsApplicationManager>();
        services.AddSingleton<IProcessAnalyzer, WindowsProcessAnalyzer>();
        services.AddSingleton<IServiceManager, WindowsServiceManager>();
        services.AddSingleton<ISecurityEngine, WindowsSecurityEngine>();
        services.AddSingleton<IRepairEngine, WindowsRepairEngine>();
        services.AddSingleton<IOptimizationEngine, HardwareAwareOptimizationEngine>();
        services.AddSingleton<IRecoveryManager, SqliteRecoveryManager>();
        services.AddSingleton<IUpdateAssessment, WindowsUpdateAssessmentService>();
        services.AddSingleton<IAiDiagnosticAssistant, LocalDiagnosticAiAssistant>();

        // ViewModels
        services.AddSingleton<DashboardViewModel>();
        services.AddSingleton<ScannerViewModel>();
        services.AddSingleton<JunkCleanerViewModel>();
        services.AddSingleton<StartupManagerViewModel>();
        services.AddSingleton<ProcessManagerViewModel>();
        services.AddSingleton<ApplicationsViewModel>();
        services.AddSingleton<SecurityCenterViewModel>();
        services.AddSingleton<WindowsRepairViewModel>();
        services.AddSingleton<OptimizationViewModel>();
        services.AddSingleton<RecoveryViewModel>();
        services.AddSingleton<AiAssistantViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }
}
