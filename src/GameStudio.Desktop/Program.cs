using Avalonia;
using Avalonia.Controls;
using GameStudio.Desktop;
using Velopack;

namespace GameStudio.Desktop;

/// <summary>
/// Process entry point of the EnJiin desktop client.
/// </summary>
public static class Program
{
    // Initialization code. Don't use any members of the host here -
    // required by the Avalonia designer tooling.

    [STAThread]
    public static void Main(string[] args)
    {
        // Must be the first statement (Velopack requirement): installs or
        // updates the app before anything else runs, and handles the
        // install/update/uninstall hooks a Velopack-managed app receives.
        VelopackApp.Build().SetArgs(args).Run();

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);
    }

    // Avalonia configuration, don't remove; also used by the visual previewer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
