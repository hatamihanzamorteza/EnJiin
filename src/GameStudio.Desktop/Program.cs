using Avalonia;
using Avalonia.Controls;
using GameStudio.Desktop;

namespace GameStudio.Desktop;

/// <summary>
/// Process entry point of the EnJiin desktop client.
/// </summary>
public static class Program
{
    // Initialization code. Don't use any members of the host here -
    // required by the Avalonia designer tooling.

    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args, ShutdownMode.OnMainWindowClose);

    // Avalonia configuration, don't remove; also used by the visual previewer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
