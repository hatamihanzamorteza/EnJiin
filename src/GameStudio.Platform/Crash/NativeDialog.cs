using System.Diagnostics;

namespace GameStudio.Platform.Crash;

/// <summary>
/// Shows a modal error dialog with the OS-native toolbox, so a crash
/// message is visible even when the UI framework itself is the reason
/// nothing can be shown. The BCL-only desktop platforms each have one
/// reliable native path: <c>MessageBoxW</c> on Windows, <c>osascript</c>
/// on macOS, <c>zenity</c>/<c>kdialog</c> on Linux; everything else
/// (and every failure inside the dialog itself) falls back to stderr,
/// because the reporter must never throw.
/// </summary>
public interface INativeDialog
{
    /// <summary>
    /// Shows an error dialog, or writes it to stderr when no native
    /// dialog is available. Never throws.
    /// </summary>
    /// <param name="title">The dialog title, for example <c>EnJiin has stopped</c>.</param>
    /// <param name="body">The body text; the first line is the headline, the rest is detail.</param>
    void ShowError(string title, string body);
}

/// <summary>
/// The production native dialog: the real OS toolbox on each platform,
/// created through <see cref="Process"/> so the report generation (and
/// the unit tests) never depend on a desktop session.
/// </summary>
public sealed class NativeDialog : INativeDialog
{
    /// <summary>Gets the shared, stateless instance.</summary>
    public static NativeDialog Default { get; } = new();

    /// <summary>Initializes the native dialog.</summary>
    private NativeDialog()
    {
    }

    /// <inheritdoc />
    public void ShowError(string title, string body)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(body);

        var headline = body.Split(
            new[] { "\r\n", "\n" },
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? body;

        try
        {
            if (OperatingSystem.IsWindows())
            {
                ShowWindows(title, headline);
                return;
            }

            if (OperatingSystem.IsMacOS())
            {
                Run("osascript", "-e", $"display dialog {Quote(headline)} with title {Quote(title)} buttons {{\"OK\"}} default button \"OK\" with icon stop");
                return;
            }

            if (TryRun("zenity", "--error", $"--title={title}", $"--text={headline}"))
            {
                return;
            }

            if (TryRun("kdialog", "--title", title, "--error", headline))
            {
                return;
            }
        }
        catch (Exception)
        {
            // A failing dialog must not mask the crash it reports.
        }

        WriteToStderr(title, body);
    }

    /// <summary>Shows the Win32 message box; returns when the user closes it.</summary>
    private static void ShowWindows(string title, string text)
    {
        // MB_ICONERROR | MB_TOPMOST | MB_SETFOREGROUND: the crash dialog
        // appears above everything, even with no application window left.
        _ = MessageBoxW(nint.Zero, text, title, 0x00000010 | 0x00040000 | 0x00010000);
    }

    private static void WriteToStderr(string title, string body)
    {
        Console.Error.WriteLine(title);
        Console.Error.WriteLine(body);
    }

    private static bool TryRun(string fileName, params string[] arguments)
    {
        try
        {
            var info = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            using var process = Process.Start(info);
            if (process is null)
            {
                return false;
            }

            process.WaitForExit(10_000);
            return process.HasExited && process.ExitCode == 0;
        }
        catch (Exception)
        {
            // Not installed, not runnable here, or a failure exit: the
            // next tool in the chain gets its turn, and stderr is the
            // end of the chain. The dialog must never throw - the
            // process is already dying when it is shown.
            return false;
        }
    }

    private static void Run(string fileName, params string[] arguments)
    {
        if (!TryRun(fileName, arguments))
        {
            WriteToStderr(fileName, "the native dialog could not be shown");
        }
    }

    private static string Quote(string text) => "\"" + text.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int MessageBoxW(nint hWnd, string text, string caption, uint type);
}
