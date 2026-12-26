using Avalonia;
using Avalonia.Controls;
using GameStudio.Desktop;
using GameStudio.Desktop.Cli;
using Velopack;

namespace GameStudio.Desktop;

/// <summary>
/// Process entry point of the EnJiin desktop client. The same
/// executable is also the command line: <c>components</c> and
/// <c>diagnose</c> subcommands run headlessly and exit (see
/// <see cref="CliProgram"/>); run modifiers
/// (<c>--first-run --accept-defaults</c>, <c>--offline</c>) adjust the
/// GUI startup.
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

    [STAThread]
    public static int Main(string[] args)
    {
        // Must be the first statement (Velopack requirement): installs or
        // updates the app before anything else runs, and handles the
        // install/update/uninstall hooks a Velopack-managed app receives.
        VelopackApp.Build().SetArgs(args).Run();

        if (CliProgram.TryHandle(args) is { } exitCode)
        {
            return exitCode;
        }

        Options = LaunchOptions.Parse(args);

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
/// <param name="AcceptDefaultsSilently">From <c>--first-run --accept-defaults</c>: a first run writes the defaults without interaction.</param>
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
