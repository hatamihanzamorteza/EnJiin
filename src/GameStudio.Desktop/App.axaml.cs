using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using GameStudio.Desktop.FirstRun;
using GameStudio.Desktop.Startup;
using GameStudio.Persistence;
using GameStudio.UI;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using GameStudio.UI.ViewModels.FirstRun;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GameStudio.Desktop;

/// <summary>
/// Composition root of the desktop client. Runs the ordered startup
/// pipeline behind the splash window, then builds the host and shows the
/// shell. Failures surface in the recovery window: the user sees the
/// redacted diagnostics, can switch the database mode, enter an external
/// connection string or point at an existing PostgreSQL installation, and
/// retry the pipeline without editing files by hand. The single-instance
/// slot, the storage roots and the file log survive a retry.
/// </summary>
public class App : Avalonia.Application
{
    private IHost? _host;
    private SingleInstanceStep? _singleInstanceStep;
    private FileLoggingStep? _fileLoggingStep;
    private StartupContext? _startupContext;
    private StartupFailureWindow? _failureWindow;
    private ActivationSignalPoller? _activationPoller;
    private MainWindow? _mainWindow;
    private UpdateWatcher? _updateWatcher;

    /// <inheritdoc />
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <inheritdoc />
    public override async void OnFrameworkInitializationCompleted()
    {
        var splash = new StartupSplashWindow();
        splash.Show();

        var context = new StartupContext();
        _startupContext = context;

        var options = Program.Options ?? new LaunchOptions();

        // The first segment decides where everything lives; only then
        // can the wizard ask meaningful questions. (The unattended
        // --first-run --accept-defaults mode never reaches the GUI: it
        // runs the wizard's view models headlessly and exits in
        // Program.Main.)
        var first = await RunStartupAsync(
            context,
            [
                _singleInstanceStep = new SingleInstanceStep(),
                new ResolveStorageStep(),
                _fileLoggingStep = new FileLoggingStep(),
                new LoadSettingsStep(),
            ],
            splash).ConfigureAwait(true);

        if (!first.Succeeded)
        {
            splash.Close();
            await ShowStartupFailureAsync(context, first, options).ConfigureAwait(true);
            base.OnFrameworkInitializationCompleted();
            return;
        }

        if (context.IsFirstRun)
        {
            // The first run never silently applies defaults: the wizard
            // collects explicit consent for every location and download.
            splash.Close();
            var outcome = await ShowFirstRunWizardAsync(
                context,
                FirstRunEntryKind.FirstRun,
                failure: null,
                options).ConfigureAwait(true);
            if (outcome is null)
            {
                // The user exited before setup completed; no settings were
                // persisted, so the next launch opens the wizard again.
                base.OnFrameworkInitializationCompleted();
                return;
            }

            LaunchMainWindow(context);
            base.OnFrameworkInitializationCompleted();
            return;
        }

        var result = await RunStartupAsync(
            context,
            [
                new ReconcileComponentsStep(options.Offline
                    ? GameStudio.Platform.Policy.MachinePolicy.Load() with { Offline = true }
                    : null),
                new StartDatabaseStep(),
                new MigrateDatabaseStep(),
            ],
            splash).ConfigureAwait(true);

        splash.Close();

        if (!result.Succeeded)
        {
            await ShowStartupFailureAsync(context, result, options).ConfigureAwait(true);
            base.OnFrameworkInitializationCompleted();
            return;
        }

        LaunchMainWindow(context);
        base.OnFrameworkInitializationCompleted();
    }

    private async Task<StartupResult> RunStartupAsync(
        StartupContext context,
        IReadOnlyList<IStartupStep> steps,
        StartupSplashWindow splash)
    {
        var pipeline = new StartupPipeline(steps);
        try
        {
            return await Task.Run(() => pipeline.RunAsync(
                context,
                (index, name) => Dispatcher.UIThread.Post(() => splash.SetStep(name))))
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            return new StartupResult(
                false,
                "Startup",
                StartupStepResult.Failure("Startup failed unexpectedly: " + ex.Message, ex),
                context.BuildDiagnostics());
        }
    }

    private void LaunchMainWindow(StartupContext context)
    {
        _host = HostComposition.BuildHost(context);
        var services = _host.Services;

        var settings = services.GetRequiredService<ISettingsService>().Load();
        services.GetRequiredService<IThemeService>().Apply(settings.ThemeMode);

        var mainWindow = new MainWindow
        {
            DataContext = services.GetRequiredService<MainWindowViewModel>(),
        };

        ApplyWindowIcon(mainWindow);
        services.GetRequiredService<IDialogService>().SetOwnerResolver(() => mainWindow);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = mainWindow;
            desktop.Exit += OnDesktopExit;
        }

        mainWindow.Show();

        // A second launch while this window is open writes the wake-up
        // file and exits; this poller brings the window to the front.
        _mainWindow = mainWindow;
        _activationPoller = ActivationSignalPoller.Start(
            _singleInstanceStep?.LockDirectory,
            BringMainWindowToFront);

        StartUpdateWatcher(context, mainWindow);
        StartHealthMarker();
    }

    /// <summary>
    /// Sets the window icon from the placeholder art shipped next to the
    /// executable, when it exists; a missing icon never fails startup.
    /// </summary>
    private static void ApplyWindowIcon(MainWindow mainWindow)
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "assets", "enjiin-icon-256.png");
            if (File.Exists(iconPath))
            {
                using var stream = File.OpenRead(iconPath);
                mainWindow.Icon = new Avalonia.Controls.WindowIcon(
                    new Avalonia.Media.Imaging.Bitmap(stream));
            }
        }
        catch (Exception)
        {
            // The icon is cosmetic; never let it break startup.
        }
    }

    /// <summary>
    /// Starts the background update checks: the coordinator owns the
    /// policy (machine policy wins, then the user's settings), and a
    /// found update shows the "Restart to update" banner. Developer runs
    /// are inside the coordinator's guard: an uninstalled app never
    /// checks the feed.
    /// </summary>
    private void StartUpdateWatcher(StartupContext context, MainWindow mainWindow)
    {
        if (context.Storage is null)
        {
            return;
        }

        var services = _host!.Services;
        var coordinator = services.GetService<GameStudio.Application.UpdateCoordinator>();
        var updateService = services.GetService<GameStudio.Application.IUpdateService>();
        if (coordinator is null || updateService is null)
        {
            return;
        }

        var policy = GameStudio.Platform.Policy.MachinePolicy.Load();
        var settings = context.Settings;

        _updateWatcher = new UpdateWatcher(
            coordinator,
            policyMode: () => GameStudio.Platform.Policy.MachinePolicy.Load().UpdateMode,
            userMode: () => settings?.UpdateMode,
            policyChannel: () => policy.UpdateChannel,
            userChannel: () => settings?.UpdateChannel,
            updateFound: availability =>
            {
                if (mainWindow.DataContext is MainWindowViewModel viewModel)
                {
                    viewModel.UpdateBanner.ShowFor(availability);
                }
            },
            logger: services.GetService<Microsoft.Extensions.Logging.ILogger<UpdateWatcher>>());

        context.Log("INFO", $"Update checks enabled (installed run: {updateService.IsInstalled}).");
    }

    /// <summary>
    /// Records this launch in the update state and marks the version
    /// healthy once the window has been up for a minute: a version that
    /// never reaches the healthy mark while a newer one launches means
    /// the previous version crashed (ADR 0008 - detected, not rolled
    /// back automatically).
    /// </summary>
    private void StartHealthMarker()
    {
        var services = _host?.Services;
        var updateService = services?.GetService<GameStudio.Application.IUpdateService>();
        var stateStore = services?.GetService<GameStudio.Application.IUpdateStateStore>();
        if (updateService?.IsInstalled is not true || stateStore is null)
        {
            return;
        }

        var version = updateService.CurrentVersion ?? ProductInfo.Version;
        var tracker = new GameStudio.Infrastructure.Updates.UpdateHealthTracker(stateStore);
        var unhealthy = tracker.BeginLaunch(version);
        if (unhealthy is not null)
        {
            _startupContext?.Log(
                "WARN",
                $"Version {unhealthy} appears to have exited before becoming healthy. " +
                "If this repeats, download the previous installer from the releases page.");
        }

        var timer = new Avalonia.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMinutes(1),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            tracker.MarkHealthy(version);
        };
        timer.Start();
    }

    /// <summary>
    /// The wake-up callback, always on the UI thread: restore a
    /// minimized window and pull it to the front.
    /// </summary>
    private void BringMainWindowToFront()
    {
        var window = _mainWindow;
        if (window is null)
        {
            return;
        }

        if (window.WindowState == Avalonia.Controls.WindowState.Minimized)
        {
            window.WindowState = Avalonia.Controls.WindowState.Normal;
        }

        window.Activate();
    }

    /// <summary>
    /// Shows a startup failure. When storage was resolved, the
    /// first-run wizard opens in recovery mode: the same screens that
    /// collected the choices offer the alternatives (existing
    /// installation, offline import, external server) and rerun the
    /// failed steps. When nothing was resolved there is nothing to
    /// reconfigure, so the plain diagnostics window remains.
    /// </summary>
    /// <param name="context">The startup context of the failed run.</param>
    /// <param name="result">The failure, with diagnostics.</param>
    /// <param name="options">The run modifiers the process started with.</param>
    /// <returns>A task that completes when the recovery wizard finished.</returns>
    private async Task ShowStartupFailureAsync(
        StartupContext context,
        StartupResult result,
        LaunchOptions options)
    {
        var failedStep = result.FailedStep ?? "Startup";
        var message = result.Failure?.FailureMessage ?? "Startup failed.";

        if (context.Storage is null)
        {
            // Another instance owns the machine or no usable storage
            // location exists: the wizard has nothing to persist to, so
            // the diagnostics window is the honest end of the line.
            var logDirectory = context.FileLog is null
                ? null
                : Path.GetDirectoryName(context.FileLog.CurrentFilePath);

            _failureWindow = new StartupFailureWindow(
                failedStep,
                message,
                result.Diagnostics,
                logDirectory);

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = _failureWindow;
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            }

            _failureWindow.Show();
            return;
        }

        await ShowFirstRunWizardAsync(
            context,
            FirstRunEntryKind.Recovery,
            (failedStep, message, result.Diagnostics),
            options).ConfigureAwait(true);
    }

    /// <summary>
    /// Builds and shows the first-run wizard and waits for its
    /// outcome. The wizard is the application's main window while it
    /// is open; closing it without finishing ends the process.
    /// </summary>
    /// <param name="context">The startup context with storage and settings resolved.</param>
    /// <param name="entry">How the wizard is opened.</param>
    /// <param name="failure">The failure that opened the wizard, in recovery mode.</param>
    /// <param name="options">The run modifiers the process started with.</param>
    /// <returns>The provisioning outcome, or null when the user exited the wizard.</returns>
    private async Task<FirstRunOutcome?> ShowFirstRunWizardAsync(
        StartupContext context,
        FirstRunEntryKind entry,
        (string FailedStep, string Message, string Diagnostics)? failure,
        LaunchOptions options)
    {
        FirstRunWizardWindow? window = null;
        var picker = new AvaloniaFolderPicker(() => window);
        var provisioner = new StartupFirstRunProvisioner(
            context,
            options.Offline
                ? GameStudio.Platform.Policy.MachinePolicy.Load() with { Offline = true }
                : null);

        var viewModel = FirstRunWizardBuilder.Build(
            entry,
            context,
            picker,
            new NpgsqlExternalDatabaseTester(),
            provisioner,
            stateRoot => new JsonSettingsService(stateRoot),
            stateRoot => new GameStudio.Infrastructure.FileSecretStore(stateRoot),
            AppContext.BaseDirectory,
            failure);

        window = new FirstRunWizardWindow(viewModel);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = window;
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        }

        window.Show();

        var outcome = await viewModel.Completion.ConfigureAwait(true);

        // Finish settles the completion task before closing the window;
        // closing again is a harmless no-op that covers both orders.
        if (outcome is not null)
        {
            window.Close();
        }

        return outcome;
    }

    private void OnDesktopExit(object? sender, EventArgs e)
    {
        try
        {
            _startupContext?.DatabaseProvisioner?.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // A cluster that refuses to stop is left for pg_ctl on the
            // next start; the exit path never blocks the user.
        }

        try
        {
            _host?.StopAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
        }
        finally
        {
            _host?.Dispose();
            _updateWatcher?.Dispose();
            _activationPoller?.Dispose();
            _fileLoggingStep?.Log?.Dispose();
            _singleInstanceStep?.Guard?.Dispose();
        }
    }
}
