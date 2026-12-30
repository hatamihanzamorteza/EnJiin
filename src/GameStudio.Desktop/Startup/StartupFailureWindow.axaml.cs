using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using GameStudio.UI;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// The last-resort failure dialog for runs that stopped before anything
/// could be reconfigured: what failed, the exact user-facing message,
/// the full redacted diagnostics with Open logs / Copy buttons. Failures
/// that can be fixed interactively (a missing component, a database
/// that will not start) open the first-run wizard's recovery entry
/// instead, which offers the alternatives and reruns the failed steps.
/// Secrets in the diagnostics are already redacted by
/// <see cref="StartupContext.BuildDiagnostics"/>.
/// </summary>
public sealed partial class StartupFailureWindow : Window
{
    private readonly string? _logDirectory;

    /// <summary>
    /// Initializes the window for the XAML runtime loader.
    /// </summary>
    public StartupFailureWindow()
        : this("Startup", string.Empty, string.Empty, null)
    {
    }

    /// <summary>
    /// Initializes the failure window from a startup result.
    /// </summary>
    /// <param name="failedStep">The name of the step that failed.</param>
    /// <param name="message">The user-facing failure message.</param>
    /// <param name="diagnostics">The redacted diagnostics text.</param>
    /// <param name="logDirectory">The directory containing the log files.</param>
    public StartupFailureWindow(
        string failedStep,
        string message,
        string diagnostics,
        string? logDirectory)
    {
        // The generated InitializeComponent assigns the named control
        // fields (StepText, MessageText, DiagnosticsText); see ADR 0018
        // for why this must never be written by hand.
        InitializeComponent();
        Icon = ProductIcon.TryGetDefault();
        StepText.Text = $"Stopped at: {failedStep}";
        MessageText.Text = message;
        DiagnosticsText.Text = diagnostics;
        _logDirectory = logDirectory;
    }

    /// <summary>Gets the diagnostics copied to the clipboard, if any.</summary>
    public string? CopiedDiagnostics { get; private set; }

    private void OnOpenLogs(object? sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_logDirectory) || !Directory.Exists(_logDirectory))
        {
            return;
        }

        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = _logDirectory,
                    UseShellExecute = true,
                },
            };
            process.Start();
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            // Opening the folder is best-effort; the path is in the
            // diagnostics text either way.
        }
    }

    private async void OnCopyDiagnostics(object? sender, RoutedEventArgs e)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            return;
        }

        var text = DiagnosticsText.Text ?? string.Empty;
        CopiedDiagnostics = text;
        await clipboard.SetTextAsync(text).ConfigureAwait(true);
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
