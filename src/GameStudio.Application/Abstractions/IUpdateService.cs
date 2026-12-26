namespace GameStudio.Application;

/// <summary>
/// How the application handles available updates.
/// </summary>
public enum UpdateMode
{
    /// <summary>Check, download in the background and apply on exit; never ask.</summary>
    Automatic,

    /// <summary>Check and download in the background, then ask before applying. The default.</summary>
    Prompt,

    /// <summary>Only check when the user asks for it in the settings.</summary>
    Manual,

    /// <summary>Never check; the machine stays on its version.</summary>
    Disabled,
}

/// <summary>
/// The result of looking at the update feed. A check that did not happen
/// (developer run, disabled mode, offline policy) or failed (feed
/// unreachable, 404/403 while the repository is private) is represented
/// by its own fields - never by an exception, because a failed check
/// must never block or nag the application.
/// </summary>
/// <param name="Checked">True when the feed was actually queried.</param>
/// <param name="IsInstalled">True when this run is a Velopack-installed app (update logic only applies then).</param>
/// <param name="UpdateAvailable">True when the feed has a newer usable version for this channel.</param>
/// <param name="CurrentVersion">The version this run is on, when installed.</param>
/// <param name="AvailableVersion">The version the feed offers, when an update is available.</param>
/// <param name="ReleaseNotes">The markdown release notes of the offered version.</param>
/// <param name="IsDowngrade">True when the offered version is lower than the current one.</param>
/// <param name="PendingRestart">True when an already-downloaded update is waiting to be applied on restart.</param>
/// <param name="FailureReason">Why the check failed, when it failed.</param>
/// <param name="SkippedReason">Why the check was skipped, when it was skipped.</param>
public sealed record UpdateAvailability(
    bool Checked,
    bool IsInstalled,
    bool UpdateAvailable,
    string? CurrentVersion,
    string? AvailableVersion,
    string? ReleaseNotes,
    bool IsDowngrade,
    bool PendingRestart,
    string? FailureReason = null,
    string? SkippedReason = null)
{
    /// <summary>An availability for a run that never queried the feed.</summary>
    /// <param name="reason">Why the check was skipped.</param>
    /// <returns>The availability.</returns>
    public static UpdateAvailability Skipped(string reason) =>
        new(false, false, false, null, null, null, false, false, SkippedReason: reason);

    /// <summary>An availability for a check that failed quietly.</summary>
    /// <param name="reason">The failure explanation for the log.</param>
    /// <returns>The availability.</returns>
    public static UpdateAvailability Failed(string reason) =>
        new(false, true, false, null, null, null, false, false, FailureReason: reason);
}

/// <summary>
/// Checks the update feed, downloads and applies updates. The
/// implementation lives in Infrastructure on top of Velopack; the feed
/// itself (GitHub Releases of this repository today, a static CDN feed
/// later) stays behind this port so the whole policy and scheduling logic
/// is testable and the feed can be replaced without touching the
/// application. The shipped client never contains credentials: the
/// default feed is unauthenticated.
/// </summary>
public interface IUpdateService
{
    /// <summary>Gets a value indicating whether this run is an installed app rather than a development run.</summary>
    bool IsInstalled { get; }

    /// <summary>Gets the version this installed run is on, or null in a development run.</summary>
    string? CurrentVersion { get; }

    /// <summary>
    /// Queries the feed for the configured channel. Never throws: a
    /// failure (including 404/403 while the repository is private, which
    /// means "feed unavailable") comes back as a failed availability.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>What the feed said.</returns>
    Task<UpdateAvailability> CheckForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Downloads the update found by the last successful check, in the
    /// background, using deltas where the feed offers them.
    /// </summary>
    /// <param name="progress">Receives progress percentages 0-100.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>True when the update is downloaded and ready to apply.</returns>
    Task<bool> DownloadUpdateAsync(Action<int>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Applies the downloaded update and restarts the application.
    /// </summary>
    void ApplyAndRestart();

    /// <summary>
    /// Applies the downloaded update when this process exits; the user
    /// keeps working undisturbed.
    /// </summary>
    void ApplyOnExit();
}

/// <summary>
/// Persists the update subsystem's state between launches: when the feed
/// was last checked, how many consecutive checks failed, and whether a
/// newly started version ever reached "healthy". A small JSON file under
/// the state root in production.
/// </summary>
public interface IUpdateStateStore
{
    /// <summary>Loads the state, or a fresh one when no file exists.</summary>
    /// <returns>The persisted state.</returns>
    UpdateStateRecord Load();

    /// <summary>Persists the state atomically.</summary>
    /// <param name="state">The state to save.</param>
    void Save(UpdateStateRecord state);
}

/// <summary>
/// The persisted state of the update subsystem.
/// </summary>
/// <param name="LastCheckUtc">When the feed was last queried.</param>
/// <param name="ConsecutiveFailures">How many checks failed in a row, for backoff.</param>
/// <param name="LastFailureReason">Why the last check failed, for the log.</param>
/// <param name="LaunchingVersion">The version whose launch began but was not yet marked healthy.</param>
/// <param name="LaunchingSinceUtc">When that launch began.</param>
/// <param name="HealthyVersion">The last version that stayed up long enough to be marked healthy.</param>
/// <param name="HealthySinceUtc">When that version was marked healthy.</param>
public sealed record UpdateStateRecord(
    DateTimeOffset? LastCheckUtc = null,
    int ConsecutiveFailures = 0,
    string? LastFailureReason = null,
    string? LaunchingVersion = null,
    DateTimeOffset? LaunchingSinceUtc = null,
    string? HealthyVersion = null,
    DateTimeOffset? HealthySinceUtc = null);
