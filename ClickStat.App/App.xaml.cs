using ClickStat.Presentation.Services.Abstractions;
using System.Windows;
using System.Diagnostics;
using System.Windows.Threading;
using ClickStat.Core.Interfaces;
using ClickStat.Core.Services;
using ClickStat.Infrastructure.Configuration;
using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Diagnostics;
using ClickStat.Infrastructure.InputMonitoring;
using ClickStat.Infrastructure.Lifecycle;
using ClickStat.Presentation;
using ClickStat.Presentation.Services;
using ClickStat.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ClickStat.App;

public partial class App : Application
{
    private static IServiceProvider ServiceProvider { get; set; } = null!;
    private bool _applicationReady;
    private bool _exitInProgress;

    public App()
    {
        PerformanceLog.Record("event", "application.construct");
        using var timing = PerformanceLog.Measure("startup.configure_services");
        var services = new ServiceCollection();
        ConfigureServices(services);
        ServiceProvider = services.BuildServiceProvider();
        ViewModelLocator.Current.ServiceProvider = ServiceProvider;
        _ = Task.Run(() => StartDiagnostics(ServiceProvider.GetRequiredService<AppPaths>()));
    }

    private async void Application_Startup(object sender, StartupEventArgs e)
    {
        PerformanceLog.Record("event", "application.start");
        try
        {
            var paths = ServiceProvider.GetRequiredService<AppPaths>();

            await DatabaseInitializer.InitializeAsync(paths.DatabasePath);
        }
        catch (Exception ex)
        {
            PerformanceLog.Record("error", "startup.database." + ex.GetType().Name);
            MessageBox.Show(
                string.Format(LocalizationService.Instance["Database.StartupError"], ex.Message),
                "ClickStat", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        MainWindow mainWindow;
        using (PerformanceLog.Measure("startup.resolve_window"))
            mainWindow = ServiceProvider.GetRequiredService<MainWindow>();

        var trayService = ServiceProvider.GetRequiredService<ITrayService>();

        trayService.ExitRequested += OnExitRequested;
        trayService.Initialize(mainWindow);
        mainWindow.Show();
        _applicationReady = true;
        ServiceProvider
            .GetRequiredService<WordProcessor>()
            .StartAutoFlush();
        PerformanceLog.Record("event", "startup.window_shown");
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (_exitInProgress) return;
            using var timing = PerformanceLog.Measure("startup.input_monitors");
            var hwnd = new System.Windows.Interop.WindowInteropHelper(mainWindow).Handle;
            ServiceProvider.GetRequiredService<IInputMonitorService>().InitializeRawInput(hwnd);
            ServiceProvider.GetRequiredService<MainViewModel>().StartMonitoring();
        }, DispatcherPriority.ContextIdle);
    }

    private static void StartDiagnostics(AppPaths paths)
    {
        try
        {
            string monitor = paths.DiagnosticsExecutablePath;
            if (!System.IO.File.Exists(monitor))
            {
                PerformanceLog.Record("error", "diagnostics.missing");
                return;
            }

            using var current = Process.GetCurrentProcess();
            var start = new ProcessStartInfo(monitor)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            start.Environment["CLICKSTAT_DIAGNOSTICS_DIR"] =
                Environment.GetEnvironmentVariable("CLICKSTAT_DIAGNOSTICS_DIR") ?? paths.DiagnosticsDirectory;
            start.ArgumentList.Add(current.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            start.ArgumentList.Add(current.StartTime.ToUniversalTime().Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Process.Start(start)?.Dispose();
            PerformanceLog.Record("event", "diagnostics.started");
        }
        catch (Exception ex)
        {
            PerformanceLog.Record("error", "diagnostics.launch." + ex.GetType().Name);
        }
    }

    private static void ConfigureServices(IServiceCollection s)
    {
        s.AddSingleton(sp => new ShutdownCoordinator(
            [
                new("keyboard-input", () => sp.GetRequiredService<IInputMonitorService>().StopMonitoringAsync()),
                new("mouse-input", () => sp.GetRequiredService<IMouseMonitorService>().StopMonitoringAsync()),
                new("gamepad-input", () => sp.GetRequiredService<GamepadMonitorService>().StopMonitoringAsync())
            ],
            [
                new("keyboard", () => sp.GetRequiredService<KeyDataProcessor>().OnApplicationExitAsync()),
                new("mouse", () => sp.GetRequiredService<IMouseStatisticsService>().OnApplicationExitAsync()),
                new("words", () => sp.GetRequiredService<WordProcessor>().OnApplicationExitAsync()),
                new("hourly-activity", () => sp.GetRequiredService<HourlyActivityProcessor>().OnApplicationExitAsync()),
                new("applications", () => sp.GetRequiredService<AppUsageProcessor>().OnApplicationExitAsync()),
                new("gamepads", () => sp.GetRequiredService<GamepadMonitorService>().OnApplicationExitAsync())
            ]));
        s.AddSingleton(AppPaths.CreateDefault());
        s.AddSingleton<KeyDataProcessor>();
        s.AddSingleton<KeyGetDataClick>();
        // Core infrastructure
        s.AddSingleton<IStartupService, StartupService>();
        s.AddSingleton<ITrayService, TrayService>();
        s.AddSingleton<IInputMonitorService, InputMonitorService>();
        s.AddSingleton<ISavingClick, SavingClickService>();
        s.AddSingleton<IGetDataClick, GetDataClickService>();

        // Mouse
        s.AddSingleton<IMouseMonitorService, MouseMonitorService>();
        s.AddSingleton<IMouseStatisticsService, MouseStatisticsService>();

        // New processors
        s.AddSingleton<WordProcessor>();
        s.AddSingleton<HourlyActivityProcessor>();
        s.AddSingleton<AppUsageProcessor>();
        s.AddSingleton<InputTemplateProcessor>();
        s.AddSingleton<TypingTrainingProcessor>();
        s.AddSingleton<ITypingTrainerWindowService, TypingTrainerWindowService>();
        s.AddSingleton<MouseDataProcessor>();  // shared instance for ActivityViewModel
        s.AddSingleton<GamepadMonitorService>();
        s.AddSingleton<IAchievementService, AchievementService>();

        // Live bus (UI thread)
        s.AddSingleton(sp => new LiveEventBus(System.Windows.Application.Current.Dispatcher));

        // Break reminder (DispatcherTimer — must be on UI thread at creation)
        s.AddSingleton<BreakReminderService>();

        // ViewModels
        s.AddTransient<OverviewViewModel>();
        s.AddTransient<KeyboardViewModel>();
        s.AddTransient<MouseViewModel>();
        s.AddTransient<ActivityViewModel>();
        s.AddTransient<WordsViewModel>();
        s.AddTransient<AppsViewModel>();
        s.AddTransient<GamepadsViewModel>();
        s.AddSingleton<TrainingProgressViewModel>(); // subscribes to the singleton trainer window service
        s.AddTransient<AchievementsViewModel>();
        s.AddTransient<SettingsViewModel>();
        s.AddSingleton<MainViewModel>();
        s.AddSingleton<MainWindow>();
    }

    private void Application_Exit(object sender, ExitEventArgs e)
    {
        PerformanceLog.Record("event", "application.exit");
        try
        {
            (ServiceProvider as IDisposable)?.Dispose();
        }
        catch (Exception ex)
        {
            PerformanceLog.Record("error", "shutdown.dispose." + ex.GetType().Name);
        }
    }
    private async void OnExitRequested()
    {
        if (_exitInProgress)
            return;

        _exitInProgress = true;

        try
        {
            await StopServicesAsync();

            Shutdown();
        }
        catch (Exception ex)
        {
            PerformanceLog.Record(
                "error",
                "shutdown." + ex.GetType().Name);

            MessageBox.Show(
                string.Format(
                    LocalizationService.Instance["Application.ExitError"],
                    ex.Message),
                "ClickStat",
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            _exitInProgress = false;
        }
    }
    private async Task StopServicesAsync()
    {
        if (!_applicationReady)
            return;
        await ServiceProvider.GetRequiredService<ShutdownCoordinator>().CompleteAsync();
    }
}
