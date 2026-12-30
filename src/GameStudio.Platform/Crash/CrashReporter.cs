using GameStudio.Platform.Storage;

namespace GameStudio.Platform.Crash;

/// <summary>
/// The last-resort safety net: an exception that escapes the
/// application - a window constructor, an async void, a background
/// thread - becomes a redacted report on disk and a native message
/// box, never a silent exit. One instance lives for the whole process
/// and is created before anything else runs (see ADR 0018).
/// </summary>
/// <remarks>
/// The reporter writes to the first usable directory of a fallback
/// chain, so a crash report survives even when the preferred location
/// is what crashed: the environment-pinned state root, then the
/// OS-standard state location, then the temp directory. Crash reports
/// live with the user's data, never inside the application folder an
/// update replaces.
/// </remarks>
public sealed class CrashReporter
{
    /// <summary>
    /// The distinct exit code of a crashed run (BSD <c>EX_SOFTWARE</c>):
    /// no healthy path of the product exits with it, so a parent process
    /// or a test can tell "the app stopped itself" from "the app blew
    /// up".
    /// </summary>
    public const int CrashExitCode = 70;

    private readonly string _productName;
    private readonly string _productVersion;
    private readonly IReadOnlyList<string> _candidateDirectories;
    private readonly INativeDialog _dialog;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();

    /// <summary>
    /// Initializes the reporter with its fallback chain and toolbox.
    /// </summary>
    /// <param name="productName">The product name used in reports and dialogs.</param>
    /// <param name="productVersion">The full informational version.</param>
    /// <param name="candidateDirectories">
    /// The fallback chain of directories for <c>crash-reports</c>, in
    /// order of preference; the first writable one wins.
    /// </param>
    /// <param name="dialog">The native dialog; defaults to <see cref="NativeDialog.Default"/>.</param>
    /// <param name="clock">The clock; defaults to the system clock.</param>
    public CrashReporter(
        string productName,
        string productVersion,
        IReadOnlyList<string> candidateDirectories,
        INativeDialog? dialog = null,
        TimeProvider? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentException.ThrowIfNullOrWhiteSpace(productVersion);
        ArgumentNullException.ThrowIfNull(candidateDirectories);

        _productName = productName;
        _productVersion = productVersion;
        _candidateDirectories = candidateDirectories;
        _dialog = dialog ?? NativeDialog.Default;
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Gets the last report this process wrote, if any.</summary>
    public CrashReport? LastReport { get; private set; }

    /// <summary>Gets the path of the last written report, if any.</summary>
    public string? LastReportPath { get; private set; }

    /// <summary>
    /// Builds the production reporter for a per-user desktop app: the
    /// state root pinned through <c>ENJIIN_STATE_ROOT</c> (tests, CI
    /// smoke runs), then the OS-standard state location, then the temp
    /// directory.
    /// </summary>
    /// <param name="productName">The product name used in reports and dialogs.</param>
    /// <param name="productVersion">The full informational version.</param>
    /// <returns>A reporter with the standard fallback chain.</returns>
    public static CrashReporter CreateDefault(string productName, string productVersion)
    {
        var candidates = new List<string>();
        var pinnedRoot = Environment.GetEnvironmentVariable(
            StorageRootResolver.StateRootVariable);
        if (!string.IsNullOrWhiteSpace(pinnedRoot))
        {
            candidates.Add(pinnedRoot);
        }

        candidates.Add(StorageLocations.GetAnchorDirectory());
        candidates.Add(Path.GetTempPath());
        return new CrashReporter(productName, productVersion, candidates);
    }

    /// <summary>
    /// Writes a redacted report for the exception to the first usable
    /// directory of the fallback chain and shows the native message box.
    /// Never throws: the reporter is what runs while the process is
    /// already dying.
    /// </summary>
    /// <param name="exception">The exception that escaped the app.</param>
    /// <param name="source">Where it surfaced, for example <c>App startup</c>.</param>
    /// <returns>The built report - <see cref="LastReportPath"/> is null when no directory of the fallback chain was usable - or null when the report could not even be built.</returns>
    public CrashReport? Report(Exception exception, string source)
    {
        CrashReport report;
        string? path = null;
        try
        {
            report = CrashReport.From(exception, _productName, _productVersion, source, _clock.GetUtcNow());
            path = WriteReport(report);
        }
        catch (Exception)
        {
            // Nothing below may depend on the report having been built.
            return null;
        }

        lock (_gate)
        {
            LastReport = report;
            LastReportPath = path;
        }

        _dialog.ShowError(
            _productName + " has stopped",
            "An unexpected error stopped " + _productName + "."
            + Environment.NewLine
            + "A crash report was written to:"
            + Environment.NewLine
            + (path ?? "(no writable location was found; the report is lost)")
            + Environment.NewLine
            + "The report contains no personal data.");
        return report;
    }

    /// <summary>
    /// Tries each candidate directory in order; the first one where the
    /// file can be created wins.
    /// </summary>
    /// <param name="report">The report to write.</param>
    /// <returns>The written path, or null when every directory failed.</returns>
    private string? WriteReport(CrashReport report)
    {
        foreach (var directory in _candidateDirectories)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                continue;
            }

            string reportsDirectory;
            string path;
            try
            {
                reportsDirectory = Path.Combine(directory, "crash-reports");
                Directory.CreateDirectory(reportsDirectory);
                path = Path.Combine(reportsDirectory, report.FileName);
                File.WriteAllText(path, report.Render());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                continue;
            }

            return path;
        }

        return null;
    }
}
