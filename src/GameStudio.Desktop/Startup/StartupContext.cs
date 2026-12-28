using GameStudio.Platform.Security;
using GameStudio.Platform.Storage;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// The mutable state one startup step hands to the next: resolved storage,
/// the file log, the loaded settings and the built host's service
/// provider. Created empty by <see cref="StartupPipeline"/> and filled in
/// step order; never a service locator for runtime code.
/// </summary>
public sealed class StartupContext
{
    /// <summary>Gets the resolved storage roots and their origins.</summary>
    public ResolvedStorage? Storage { get; set; }

    /// <summary>Gets the rolling file log opened during startup.</summary>
    public Platform.IO.RollingFileLog? FileLog { get; set; }

    /// <summary>Gets the loaded application settings.</summary>
    public AppSettings? Settings { get; set; }

    /// <summary>Gets or sets the validated database connection string of this startup.</summary>
    public string? DatabaseConnectionString { get; set; }

    /// <summary>Gets or sets the component statuses produced by reconciliation.</summary>
    public IReadOnlyList<GameStudio.Application.ComponentStatus>? ComponentStatuses { get; set; }

    /// <summary>Gets or sets the managed database provisioner, when one was started.</summary>
    public GameStudio.Application.IDatabaseProvisioner? DatabaseProvisioner { get; set; }

    /// <summary>Gets a value indicating whether the first-run flow ran during this startup.</summary>
    public bool IsFirstRun { get; set; }

    /// <summary>Gets or sets the cancellation token that follows the whole startup, re-armed per provisioning run.</summary>
    public CancellationToken CancellationToken { get; set; }

    /// <summary>
    /// Writes one entry to the file log when it is available; safe to call
    /// before the logging step has run.
    /// </summary>
    /// <param name="level">The level name.</param>
    /// <param name="message">The message.</param>
    public void Log(string level, string message)
    {
        FileLog?.Write(level, message);
    }

    /// <summary>
    /// Builds the diagnostics text for the failure dialog: product
    /// version, OS, storage roots and recent log lines, with secrets
    /// redacted.
    /// </summary>
    /// <returns>Multi-line diagnostics text safe to copy to the clipboard.</returns>
    public string BuildDiagnostics()
    {
        var lines = new List<string>
        {
            $"Product: EnJiin {ProductInfo.InformationalVersion}",
            $"Operating system: {Environment.OSVersion.VersionString} ({Environment.OSVersion.Platform})",
            $"64-bit process: {Environment.Is64BitProcess}",
            $"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}",
        };

        if (Storage is not null)
        {
            lines.Add($"State root: {Storage.StateRoot} ({Storage.StateRootSource})");
            lines.Add($"Components root: {Storage.ComponentsRoot} ({Storage.ComponentsRootSource})");
            lines.Add($"Workspace root: {Storage.WorkspaceRoot} ({Storage.WorkspaceRootSource})");
        }

        lines.Add($"First run: {IsFirstRun}");

        if (FileLog is not null && File.Exists(FileLog.CurrentFilePath))
        {
            lines.Add("Recent log entries:");
            try
            {
                var tail = File.ReadAllLines(FileLog.CurrentFilePath).TakeLast(30);
                lines.AddRange(tail.Select(line => SecretRedactor.Redact(line)));
            }
            catch (IOException)
            {
                lines.Add("  (log unreadable)");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}
