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
/// shell. Failures surface in the actionable startup dialog with the
/// redacted diagnostics and the log folder.
/// </summary>
public class App : Avalonia.Application
{
    private IHost? _host;
    private SingleInstanceStep? _singleInstanceStep;
    private FileLoggingStep? _fileLoggingStep;
    private StartupContext? _startupContext;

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

        var pipeline = new StartupPipeline(
        [
            _singleInstanceStep = new SingleInstanceStep(),
            new ResolveStorageStep(),
            _fileLoggingStep = new FileLoggingStep(),
            new LoadSettingsStep(),
            new ReconcileComponentsStep(),
            new StartDatabaseStep(),
            new MigrateDatabaseStep(),
        ]);

        var context = new StartupContext();
        _startupContext = context;
        StartupResult result;

        try
        {
            result = await Task.Run(() => pipeline.RunAsync(
                context,
                (index, name) => Dispatcher.UIThread.Post(() => splash.SetStep(name))))
                .ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new StartupResult(
                false,
                "Startup",
                StartupStepResult.Failure("Startup failed unexpectedly: " + ex.Message, ex),
                context.BuildDiagnostics());
        }

        if (!result.Succeeded)
        {
            splash.Close();
            ShowStartupFailure(context, result);
            base.OnFrameworkInitializationCompleted();
            return;
        }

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

        splash.Close();
        mainWindow.Show();
        base.OnFrameworkInitializationCompleted();
    }

    private void ShowStartupFailure(StartupContext context, StartupResult result)
    {
        var logDirectory = context.FileLog is null
            ? null
            : Path.GetDirectoryName(context.FileLog.CurrentFilePath);

        var failureWindow = new StartupFailureWindow(
            result.FailedStep ?? "Startup",
            result.Failure?.FailureMessage ?? "Startup failed.",
            result.Diagnostics,
            logDirectory);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = failureWindow;
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        }

        failureWindow.Show();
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
            _fileLoggingStep?.Log?.Dispose();
            _singleInstanceStep?.Guard?.Dispose();
        }
    }
}
