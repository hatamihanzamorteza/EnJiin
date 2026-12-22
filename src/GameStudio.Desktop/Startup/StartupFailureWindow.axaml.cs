using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// The actionable failure dialog: what failed, the exact user-facing
/// message, the full diagnostics with Open logs / Copy buttons, and the
/// recovery panel. Instead of a dead end ("open Settings" in a process
/// that is about to exit), the window lets the user switch the database
/// mode, enter an external connection string or point at an existing
/// PostgreSQL directory, and reruns the startup pipeline with those
/// choices. Secrets in the diagnostics are already redacted by
/// <see cref="StartupContext.BuildDiagnostics"/>.
/// </summary>
public sealed partial class StartupFailureWindow : Window
{
    private readonly string? _logDirectory;
    private StartupRecoveryViewModel? _recovery;

    /// <summary>
    /// Initializes the window for the XAML runtime loader.
    /// </summary>
    public StartupFailureWindow()
        : this("Startup", string.Empty, string.Empty, null)
    {
    }

    /// <summary>Initializes the failure window from a startup result.</summary>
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
        InitializeComponent();
        StepText.Text = $"Stopped at: {failedStep}";
        MessageText.Text = message;
        DiagnosticsText.Text = diagnostics;
        _logDirectory = logDirectory;
    }

    /// <summary>
    /// Occurs when the user saved recovery choices and asked to rerun
    /// the startup pipeline. The handler receives the window so it can
    /// close it when the retry succeeds.
    /// </summary>
    public event EventHandler<StartupRecoveryViewModel>? RetryRequested;

    /// <summary>Gets the diagnostics copied to the clipboard, if any.</summary>
    public string? CopiedDiagnostics { get; private set; }

    /// <summary>
    /// Attaches the recovery panel to the settings the failed run used.
    /// </summary>
    /// <param name="recovery">The recovery view model built from the current settings.</param>
    public void AttachRecovery(StartupRecoveryViewModel recovery)
    {
        _recovery = recovery ?? throw new ArgumentNullException(nameof(recovery));
        DataContext = recovery;
    }

    /// <summary>
    /// Updates the window for a later failure after a retry.
    /// </summary>
    /// <param name="failedStep">The name of the step that failed this time.</param>
    /// <param name="message">The user-facing failure message.</param>
    /// <param name="diagnostics">The redacted diagnostics text.</param>
    public void UpdateForRetry(string failedStep, string message, string diagnostics)
    {
        StepText.Text = $"Stopped at: {failedStep}";
        MessageText.Text = message;
        DiagnosticsText.Text = diagnostics;
    }

    private void InitializeComponent()
    {
        Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(this);
    }

    private async void OnSaveAndRetry(object? sender, RoutedEventArgs e)
    {
        if (_recovery is null)
        {
            return;
        }

        RetryButton.IsEnabled = false;
        try
        {
            var recovery = _recovery;
            await recovery.SaveAndRetryAsync();
            RetryRequested?.Invoke(this, recovery);
        }
        finally
        {
            RetryButton.IsEnabled = true;
        }
    }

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
        await clipboard.SetTextAsync(text);
    }

    private void OnClose(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
