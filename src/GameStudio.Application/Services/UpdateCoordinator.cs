namespace GameStudio.Application;

/// <summary>
/// What the caller should do after a check looked at the feed.
/// </summary>
public enum UpdateAction
{
    /// <summary>Nothing to show or apply.</summary>
    None,

    /// <summary>An update is available: show the "Restart to update" banner with the release notes.</summary>
    NotifyUser,

    /// <summary>The update was downloaded and will be applied when the app exits (automatic mode).</summary>
    AppliedOnExit,
}

/// <summary>
/// The outcome of one coordinator run.
/// </summary>
/// <param name="Availability">What the feed said (or why the check was skipped).</param>
/// <param name="Action">What the caller should do.</param>
public sealed record UpdateOutcome(UpdateAvailability Availability, UpdateAction Action);

/// <summary>
/// Decides when the update feed is consulted and what happens with the
/// answer, so the policy is unit-testable without Velopack, timers or a
/// UI. Rules implemented here:
///
/// - Only installed apps check; a development run never touches update
///   logic.
/// - The machine policy's mode and channel outrank the user's settings;
///   the effective mode decides what happens.
/// - Checks are rate-limited and back off after failures: a broken feed
///   (404/403 while the repository is private) is logged quietly and
///   retried later, never nagged about and never fatal.
/// - A failed check never blocks anything; a failed download leaves the
///   next scheduled check to retry.
/// - An offered version below <see cref="ProductUpdatePolicy.MinimumSupportedVersion"/>
///   is refused (defends against a broken or hostile feed).
/// </summary>
public sealed class UpdateCoordinator
{
    private readonly IUpdateService _updateService;
    private readonly IUpdateStateStore _stateStore;
    private readonly TimeProvider _clock;

    /// <summary>
    /// Initializes the coordinator.
    /// </summary>
    /// <param name="updateService">The update port (Velopack adapter in production).</param>
    /// <param name="stateStore">Persists last-check and health state.</param>
    /// <param name="clock">The clock; defaults to the system.</param>
    public UpdateCoordinator(
        IUpdateService updateService,
        IUpdateStateStore stateStore,
        TimeProvider? clock = null)
    {
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>Gets how often the feed is checked at most.</summary>
    public static TimeSpan CheckInterval { get; } = TimeSpan.FromHours(4);

    /// <summary>Gets the longest the backoff grows to.</summary>
    public static TimeSpan MaxBackoff { get; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Resolves the effective update mode: machine policy wins, then the
    /// user's setting, then the default (prompt - check and download
    /// quietly, ask before applying).
    /// </summary>
    /// <param name="policyMode">The mode forced by machine policy, if any.</param>
    /// <param name="userMode">The user's mode, if set.</param>
    /// <returns>The effective mode.</returns>
    public static UpdateMode ResolveMode(string? policyMode, string? userMode)
    {
        var text = !string.IsNullOrWhiteSpace(policyMode) ? policyMode : userMode;
        return ParseMode(text) ?? UpdateMode.Prompt;
    }

    /// <summary>
    /// Whether a scheduled check should run now: not before the interval
    /// elapsed, and after failures only after the doubled backoff.
    /// </summary>
    /// <param name="state">The persisted state.</param>
    /// <returns>True when a check is due.</returns>
    public bool IsCheckDue(UpdateStateRecord state)
    {
        if (!_updateService.IsInstalled)
        {
            return false;
        }

        if (state.LastCheckUtc is not { } lastCheck)
        {
            return true;
        }

        var elapsed = _clock.GetUtcNow() - lastCheck;
        var required = state.ConsecutiveFailures == 0
            ? CheckInterval
            : Backoff(state.ConsecutiveFailures);
        return elapsed >= required;
    }

    /// <summary>
    /// Runs the scheduled check for the effective mode. Manual and
    /// disabled modes never contact the feed here; the user asks
    /// explicitly through <see cref="CheckNowAsync"/>.
    /// </summary>
    /// <param name="mode">The effective update mode.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The outcome.</returns>
    public async Task<UpdateOutcome> RunScheduledCheckAsync(UpdateMode mode, CancellationToken cancellationToken)
    {
        if (!_updateService.IsInstalled)
        {
            return new UpdateOutcome(UpdateAvailability.Skipped("not an installed run"), UpdateAction.None);
        }

        if (mode is UpdateMode.Disabled or UpdateMode.Manual)
        {
            return new UpdateOutcome(
                UpdateAvailability.Skipped($"update mode is {mode.ToString().ToLowerInvariant()}"), UpdateAction.None);
        }

        var state = _stateStore.Load();
        if (!IsCheckDue(state))
        {
            return new UpdateOutcome(UpdateAvailability.Skipped("the last check is recent"), UpdateAction.None);
        }

        return await CheckNowCoreAsync(mode, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The user explicitly asked for a check: rate limits and mode do not
    /// stand in the way, only a disabled policy or a development run.
    /// </summary>
    /// <param name="policyMode">The mode forced by machine policy, if any.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The outcome.</returns>
    public async Task<UpdateOutcome> CheckNowAsync(string? policyMode, CancellationToken cancellationToken)
    {
        if (!_updateService.IsInstalled)
        {
            return new UpdateOutcome(UpdateAvailability.Skipped("not an installed run"), UpdateAction.None);
        }

        if (string.IsNullOrWhiteSpace(policyMode)
            || ParseMode(policyMode) is not UpdateMode.Disabled)
        {
            return await CheckNowCoreAsync(UpdateMode.Prompt, cancellationToken).ConfigureAwait(false);
        }

        return new UpdateOutcome(
            UpdateAvailability.Skipped("updates are disabled by machine policy"), UpdateAction.None);
    }

    private async Task<UpdateOutcome> CheckNowCoreAsync(UpdateMode mode, CancellationToken cancellationToken)
    {
        var availability = await _updateService.CheckForUpdateAsync(cancellationToken).ConfigureAwait(false);

        var state = _stateStore.Load();
        if (!availability.Checked)
        {
            // A failed check is quiet: it counts for backoff and lands in
            // the log, never on the user's screen.
            var failures = (availability.FailureReason is null ? 0 : state.ConsecutiveFailures) + 1;
            var next = state with
            {
                LastCheckUtc = _clock.GetUtcNow(),
                ConsecutiveFailures = availability.FailureReason is null ? 0 : failures,
                LastFailureReason = availability.FailureReason,
            };
            _stateStore.Save(next);
            return new UpdateOutcome(availability, UpdateAction.None);
        }

        _stateStore.Save(state with
        {
            LastCheckUtc = _clock.GetUtcNow(),
            ConsecutiveFailures = 0,
            LastFailureReason = null,
        });

        if (!availability.UpdateAvailable)
        {
            return new UpdateOutcome(availability, UpdateAction.None);
        }

        if (availability.AvailableVersion is { } offered
            && ProductUpdatePolicy.MinimumSupportedVersion is { } minimum
            && IsBelowMinimum(offered, minimum))
        {
            // The feed offers something older than this build supports:
            // refuse quietly and log it.
            return new UpdateOutcome(
                availability with
                {
                    UpdateAvailable = false,
                    SkippedReason = $"the offered version {offered} is below the minimum supported {minimum}",
                },
                UpdateAction.None);
        }

        if (mode == UpdateMode.Automatic)
        {
            var downloaded = await _updateService.DownloadUpdateAsync(null, cancellationToken).ConfigureAwait(false);
            if (downloaded)
            {
                _updateService.ApplyOnExit();
                return new UpdateOutcome(availability, UpdateAction.AppliedOnExit);
            }

            // The download failed; the next scheduled check retries.
            return new UpdateOutcome(availability, UpdateAction.None);
        }

        // Prompt mode: the UI shows the banner and the user decides.
        return new UpdateOutcome(availability, UpdateAction.NotifyUser);
    }

    private static TimeSpan Backoff(int consecutiveFailures)
    {
        // 4h doubled per failure, capped at 24h.
        var powers = Math.Min(consecutiveFailures, 3);
        var backoff = CheckInterval * Math.Pow(2, powers);
        return backoff > MaxBackoff ? MaxBackoff : backoff;
    }

    private static UpdateMode? ParseMode(string? text)
    {
        return text?.Trim().ToLowerInvariant() switch
        {
            "automatic" or "auto" => UpdateMode.Automatic,
            "prompt" => UpdateMode.Prompt,
            "manual" => UpdateMode.Manual,
            "disabled" or "off" => UpdateMode.Disabled,
            _ => null,
        };
    }

    private static bool IsBelowMinimum(string offered, string minimum)
    {
        return Version.TryParse(offered, out var offeredVersion)
            && Version.TryParse(minimum, out var minimumVersion)
            && offeredVersion < minimumVersion;
    }
}

/// <summary>
/// Product-level update policy constants.
/// </summary>
public static class ProductUpdatePolicy
{
    /// <summary>
    /// The oldest version this build accepts updates to. Guards against a
    /// broken or hostile feed offering an ancient (or attacker-crafted)
    /// downgrade. Velopack refuses downgrades by itself; this adds a
    /// floor above zero. Kept in sync with the data migration guard,
    /// which independently refuses to open newer databases.
    /// </summary>
    public const string MinimumSupportedVersion = "0.1.0";
}
