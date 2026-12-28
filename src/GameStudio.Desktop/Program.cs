using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using GameStudio.Desktop;
using GameStudio.Desktop.Cli;
using GameStudio.Desktop.FirstRun;
using Velopack;

namespace GameStudio.Desktop;

/// <summary>
/// Process entry point of the EnJiin desktop client. The same
/// executable is also the command line: <c>components</c>,
/// <c>update</c> and <c>diagnose</c> subcommands run headlessly and exit
/// (see <see cref="CliProgram"/>); <c>--first-run --accept-defaults</c>
/// runs the unattended first run and exits (see
/// <see cref="HeadlessFirstRun"/>); <c>--offline</c> adjusts the GUI
/// startup.
/// </summary>
public static class Program
{
    // Initialization code. Don't use any members of the host here -
    // required by the Avalonia designer tooling.

    /// <summary>
    /// The parsed run modifiers, set before the Avalonia app builds; the
    /// designer never sets it.
    /// </summary>
    internal static LaunchOptions? Options { get; private set; }

    /// <summary>
    /// The process-wide crash reporter, created before anything else can
    /// fail; the designer never sets it. Every global handler in
    /// <see cref="Main"/> and the startup shell in <c>App</c> route
    /// through it, so no unhandled exception can leave the process
    /// without a report and a visible dialog (ADR 0018).
    /// </summary>
    internal static GameStudio.Platform.Crash.CrashReporter? CrashReporter { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        // The safety net goes in before anything else runs - before the
        // installer hooks, the CLI and the GUI - so an exception at any
        // later point (a window constructor, an async void, a background
        // thread) reaches a redacted report on disk and a native
        // message box instead of a silent exit.
        var crashReporter = CrashReporter = GameStudio.Platform.Crash.CrashReporter.CreateDefault(
            ProductInfo.ProductName,
            ProductInfo.InformationalVersion);

        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            // The process is dying; record, tell the user, exit with the
            // distinct crash code.
            crashReporter.Report(
                eventArgs.ExceptionObject as Exception
                    ?? new InvalidOperationException(eventArgs.ExceptionObject.ToString()),
                "AppDomain.UnhandledException");
            Environment.Exit(GameStudio.Platform.Crash.CrashReporter.CrashExitCode);
        };

        TaskScheduler.UnobservedTaskException += (_, eventArgs) =>
        {
            // An exception that escaped a background task and only
            // surfaced at garbage-collection time: record it and keep the
            // healthy session running; killing the app from a finalizer
            // thread would trade a logged defect for user-visible data
            // loss. (Overridable in ADR 0018.)
            crashReporter.Report(eventArgs.Exception, "TaskScheduler.UnobservedTaskException");
            eventArgs.SetObserved();
        };

        Dispatcher.UIThread.UnhandledException += (_, eventArgs) =>
        {
            // A UI-thread fault outside the startup flow (an event
            // handler, a dispatcher callback). The reporter shows the
            // dialog; the loop is then shut down with the crash code so
            // the app never limps on in an unknown state.
            crashReporter.Report(eventArgs.Exception, "Dispatcher.UnhandledException");
            eventArgs.Handled = true;
            if (Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown(GameStudio.Platform.Crash.CrashReporter.CrashExitCode);
            }
            else
            {
                Environment.Exit(GameStudio.Platform.Crash.CrashReporter.CrashExitCode);
            }
        };

        // Must be the first statement of the app itself (Velopack
        // requirement): installs or updates the app before anything else
        // runs, and handles the install/update/uninstall hooks a
        // Velopack-managed app receives.
        VelopackApp.Build().SetArgs(args).Run();

        if (CliProgram.TryHandle(args) is { } exitCode)
        {
            return exitCode;
        }

        Options = LaunchOptions.Parse(args);

        // The unattended first run: the command line is the explicit
        // consent, so the wizard's view models run headlessly and the
        // process exits when provisioning finishes. Scripts and CI use
        // it; a desktop session is never needed.
        if (Options.AcceptDefaultsSilently)
        {
            return HeadlessFirstRun.RunAsync(Options.Offline).GetAwaiter().GetResult();
        }

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);
        return 0;
    }

    // Avalonia configuration, don't remove; also used by the visual previewer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}

/// <summary>
/// Run modifiers for the GUI startup, parsed from the command line.
/// </summary>
/// <param name="AcceptDefaultsSilently">From <c>--first-run --accept-defaults</c>: the wizard's view models run unattended and the process exits (0 set up or already set up, 1 failed).</param>
/// <param name="Offline">From <c>--offline</c>: this session attempts no network access (mirrors the machine policy's offline mode for one run).</param>
internal sealed record LaunchOptions(
    bool AcceptDefaultsSilently = false,
    bool Offline = false)
{
    public static LaunchOptions Parse(string[] args)
    {
        var acceptDefaults = args.Contains("--accept-defaults", StringComparer.Ordinal)
            || args.Contains("--first-run", StringComparer.Ordinal) && args.Contains("--accept-defaults", StringComparer.Ordinal);
        var offline = args.Contains("--offline", StringComparer.Ordinal);
        return new LaunchOptions(acceptDefaults, offline);
    }
}
