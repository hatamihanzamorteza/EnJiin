using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using GameStudio.Desktop.Startup;
using GameStudio.Persistence;
using GameStudio.UI;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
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

        var result = await RunStartupAsync(
            context,
            [
                _singleInstanceStep = new SingleInstanceStep(),
                new ResolveStorageStep(),
                _fileLoggingStep = new FileLoggingStep(),
                new LoadSettingsStep(),
                new ReconcileComponentsStep(),
                new StartDatabaseStep(),
                new MigrateDatabaseStep(),
            ],
            splash).ConfigureAwait(true);

        if (!result.Succeeded)
        {
            splash.Close();
            ShowStartupFailure(context, result);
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

    private void ShowStartupFailure(StartupContext context, StartupResult result)
    {
        var logDirectory = context.FileLog is null
            ? null
            : Path.GetDirectoryName(context.FileLog.CurrentFilePath);

        _failureWindow = new StartupFailureWindow(
            result.FailedStep ?? "Startup",
            result.Failure?.FailureMessage ?? "Startup failed.",
            result.Diagnostics,
            logDirectory);

        // One subscription lasts for the window's lifetime; retries
        // update the window in place instead of stacking handlers.
        _failureWindow.RetryRequested += (_, _) => OnRetryRequested(_failureWindow);
        AttachRecovery(_failureWindow, context);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = _failureWindow;
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        }

        _failureWindow.Show();
    }

    private void AttachRecovery(StartupFailureWindow window, StartupContext context)
    {
        // Without resolved storage there is nowhere to persist choices;
        // the diagnostics remain available either way.
        if (context.Storage is null)
        {
            return;
        }

        var stateRoot = context.Storage.StateRoot;
        var settings = context.Settings ?? AppSettings.Default;
        var recovery = new StartupRecoveryViewModel(
            settings,
            new JsonSettingsService(stateRoot),
            new GameStudio.Infrastructure.FileSecretStore(stateRoot));
        window.AttachRecovery(recovery);
    }

    private async void OnRetryRequested(StartupFailureWindow failureWindow)
    {
        var previous = _startupContext;
        if (previous?.Storage is null)
        {
            return;
        }

        var splash = new StartupSplashWindow();
        splash.Show();

        // Storage roots, the file log and the single-instance slot carry
        // over; everything the failed run derived from settings is
        // recomputed from the newly saved values.
        var context = new StartupContext
        {
            Storage = previous.Storage,
            FileLog = previous.FileLog,
        };
        _startupContext = context;

        var result = await RunStartupAsync(
            context,
            [
                new LoadSettingsStep(),
                new ReconcileComponentsStep(),
                new StartDatabaseStep(),
                new MigrateDatabaseStep(),
            ],
            splash).ConfigureAwait(true);

        splash.Close();

        if (result.Succeeded)
        {
            failureWindow.Close();
            _failureWindow = null;

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
            }

            LaunchMainWindow(context);
            return;
        }

        failureWindow.UpdateForRetry(
            result.FailedStep ?? "Startup",
            result.Failure?.FailureMessage ?? "Startup failed.",
            result.Diagnostics);
        AttachRecovery(failureWindow, context);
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
            _activationPoller?.Dispose();
            _fileLoggingStep?.Log?.Dispose();
            _singleInstanceStep?.Guard?.Dispose();
        }
    }
}
