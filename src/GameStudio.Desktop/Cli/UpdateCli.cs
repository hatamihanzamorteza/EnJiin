using System.Text.Encodings.Web;
using System.Text.Json;
using GameStudio.Application;

namespace GameStudio.Desktop.Cli;

/// <summary>
/// The parsed options of an update command.
/// </summary>
/// <param name="Channel">The resolved channel name (Stable, Beta or Nightly).</param>
/// <param name="Json">Print machine-readable JSON instead of prose.</param>
/// <param name="NoRestart">Apply stages the update for the next process exit instead of restarting.</param>
internal sealed record UpdateCliOptions(
    string Channel = "Stable",
    bool Json = false,
    bool NoRestart = false);

/// <summary>
/// The headless update commands: check, download, apply and status. They
/// drive the same <see cref="IUpdateService"/> and
/// <see cref="UpdateCoordinator"/> the GUI's watcher and banner use, so a
/// scripted run and a desktop session see exactly the same feed, channel
/// and policy behaviour - but none of it needs a display.
///
/// The commands never name a feed themselves. Feed redirection exists
/// only through the machine policy's update feed override (ADR 0011):
/// an administrator's file, not a user-level variable, so a real
/// installation cannot be pointed at someone else's feed.
///
/// Exit codes, stable for scripts:
/// <c>0</c> the command completed, nothing needs doing;
/// <c>1</c> the operation failed (feed unavailable, download failed,
/// offline policy, updates disabled by machine policy);
/// <c>2</c> usage error, printed by <see cref="CliProgram"/>;
/// <c>3</c> check: an update is available and was not applied;
/// <c>4</c> this copy is not an installed application.
/// </summary>
internal sealed class UpdateCli
{
    private static readonly JsonSerializerOptions JsonSettings = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // CLI output goes to a terminal or a pipe, never into HTML; the
        // relaxed encoder keeps + and other plain characters readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly IUpdateService _updateService;
    private readonly UpdateCoordinator _coordinator;
    private readonly IUpdateStateStore _stateStore;
    private readonly string? _policyUpdateMode;
    private readonly string? _userUpdateMode;
    private readonly bool _offline;
    private readonly TextWriter _output;

    /// <summary>
    /// Initializes the command group.
    /// </summary>
    /// <param name="updateService">The update port (the Velopack adapter in production).</param>
    /// <param name="coordinator">The coordinator shared with the GUI: rate limits and records every check.</param>
    /// <param name="stateStore">Persists last-check and health state; read by the status command.</param>
    /// <param name="policyUpdateMode">The update mode forced by machine policy, if any.</param>
    /// <param name="userUpdateMode">The user's update mode, if set (shown by status; only policy can refuse).</param>
    /// <param name="offline">True when the offline policy forbids contacting the feed.</param>
    /// <param name="output">Where prose and JSON are written.</param>
    public UpdateCli(
        IUpdateService updateService,
        UpdateCoordinator coordinator,
        IUpdateStateStore stateStore,
        string? policyUpdateMode,
        string? userUpdateMode,
        bool offline,
        TextWriter output)
    {
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _policyUpdateMode = policyUpdateMode;
        _userUpdateMode = userUpdateMode;
        _offline = offline;
        _output = output;
    }

    /// <summary>
    /// Checks the effective channel for a newer release. The check goes
    /// through the coordinator, so it records the last-check time and the
    /// quiet failure count exactly like the GUI's background check.
    /// </summary>
    /// <param name="options">The parsed options.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The exit code.</returns>
    public int Check(UpdateCliOptions options, CancellationToken cancellationToken)
    {
        if (RefuseBlockedPolicy("check", options) is { } refused)
        {
            return refused;
        }

        var availability = _coordinator
            .CheckNowAsync(_policyUpdateMode, cancellationToken)
            .GetAwaiter().GetResult().Availability;

        if (availability.FailureReason is not null)
        {
            Say(options,
                $"Update feed unavailable: {availability.FailureReason}",
                FailureJson("check", options, availability.FailureReason));
            return 1;
        }

        if (availability.SkippedReason is not null)
        {
            // The coordinator refused the offered release (below the
            // minimum supported version): there is nothing to update to.
            Say(options,
                $"Update check skipped: {availability.SkippedReason}.",
                new
                {
                    command = "check",
                    channel = options.Channel,
                    installed = true,
                    currentVersion = availability.CurrentVersion,
                    updateAvailable = false,
                    availableVersion = (string?)null,
                    isDowngrade = false,
                    pendingRestart = false,
                    notes = (string?)null,
                    reason = availability.SkippedReason,
                });
            return 0;
        }

        if (!availability.UpdateAvailable)
        {
            Say(options,
                $"EnJiin {availability.CurrentVersion} is up to date.",
                AvailabilityJson("check", options, availability));
            return 0;
        }

        var human = availability.PendingRestart
            ? $"Version {availability.AvailableVersion} is downloaded and applies the next time EnJiin exits."
            : $"Update available: {availability.CurrentVersion} -> {availability.AvailableVersion}.";
        Say(options, human, AvailabilityJson("check", options, availability));

        if (!options.Json && availability.ReleaseNotes is { Length: > 0 } notes)
        {
            foreach (var line in notes.Split('\n'))
            {
                _output.WriteLine($"  {line.TrimEnd('\r')}");
            }
        }

        // An update exists and this command did not apply it.
        return 3;
    }

    /// <summary>
    /// Downloads the newest release of the effective channel into the
    /// local update cache without applying it.
    /// </summary>
    /// <param name="options">The parsed options.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The exit code.</returns>
    public int Download(UpdateCliOptions options, CancellationToken cancellationToken)
    {
        if (RefuseBlockedPolicy("download", options) is { } refused)
        {
            return refused;
        }

        var availability = _coordinator
            .CheckNowAsync(_policyUpdateMode, cancellationToken)
            .GetAwaiter().GetResult().Availability;
        var failure = InspectAvailability("download", options, availability);
        if (failure is not null)
        {
            return failure.Value;
        }

        if (availability.PendingRestart)
        {
            Say(options,
                $"Version {availability.AvailableVersion} is already downloaded; it applies the next time EnJiin exits.",
                AvailabilityJson("download", options, availability));
            return 0;
        }

        var downloaded = _updateService
            .DownloadUpdateAsync(Progress(options, availability.AvailableVersion), cancellationToken)
            .GetAwaiter().GetResult();
        if (!downloaded)
        {
            Say(options,
                "The update did not download: the feed or the network failed. Nothing was changed; the next scheduled check retries.",
                FailureJson("download", options, "the update did not download"));
            return 1;
        }

        FinishProgress(options);
        Say(options,
            $"Downloaded EnJiin {availability.AvailableVersion}. Run 'EnJiin update apply' to install it.",
            AvailabilityJson("download", options, availability));
        return 0;
    }

    /// <summary>
    /// Applies the newest release of the effective channel. Without
    /// <c>--no-restart</c> the application restarts as the new version;
    /// with it, the update applies when this process exits, which is how
    /// a scripted run applies an update and continues.
    /// </summary>
    /// <param name="options">The parsed options.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>The exit code.</returns>
    public int Apply(UpdateCliOptions options, CancellationToken cancellationToken)
    {
        if (RefuseBlockedPolicy("apply", options) is { } refused)
        {
            return refused;
        }

        var availability = _coordinator
            .CheckNowAsync(_policyUpdateMode, cancellationToken)
            .GetAwaiter().GetResult().Availability;
        var failure = InspectAvailability("apply", options, availability);
        if (failure is not null)
        {
            return failure.Value;
        }

        if (availability.PendingRestart)
        {
            // A previous apply already staged the update; queueing the
            // same hooks again would change nothing.
            Say(options,
                $"Version {availability.AvailableVersion} is already downloaded and applies the next time EnJiin exits.",
                AvailabilityJson("apply", options, availability));
            return 0;
        }

        var downloaded = _updateService
            .DownloadUpdateAsync(Progress(options, availability.AvailableVersion), cancellationToken)
            .GetAwaiter().GetResult();
        if (!downloaded)
        {
            Say(options,
                "The update did not download: the feed or the network failed. Nothing was changed; the next scheduled check retries.",
                FailureJson("apply", options, "the update did not download"));
            return 1;
        }

        FinishProgress(options);
        if (options.NoRestart)
        {
            _updateService.ApplyOnExit();
            Say(options,
                $"EnJiin {availability.AvailableVersion} will be applied when this EnJiin process exits.",
                AvailabilityJson("apply", options, availability));
            return 0;
        }

        _updateService.ApplyAndRestart();
        Say(options,
            $"Applying EnJiin {availability.AvailableVersion}; the application restarts as the new version.",
            AvailabilityJson("apply", options, availability));
        return 0;
    }

    /// <summary>
    /// Reports the local update state without contacting any feed: the
    /// installed version, the effective channel and mode, and the
    /// persisted last-check state.
    /// </summary>
    /// <param name="options">The parsed options.</param>
    /// <returns>The exit code, always 0.</returns>
    public int Status(UpdateCliOptions options)
    {
        var state = _stateStore.Load();
        var mode = UpdateCoordinator.ResolveMode(_policyUpdateMode, _userUpdateMode);
        var installed = _updateService.IsInstalled;
        var current = _updateService.CurrentVersion;

        if (options.Json)
        {
            _output.WriteLine(JsonSerializer.Serialize(new
            {
                command = "status",
                channel = options.Channel,
                installed,
                currentVersion = current,
                productVersion = ProductInfo.InformationalVersion,
                updateMode = mode.ToString().ToLowerInvariant(),
                offline = _offline,
                lastCheckUtc = state.LastCheckUtc,
                consecutiveFailures = state.ConsecutiveFailures,
                lastFailureReason = state.LastFailureReason,
                healthyVersion = state.HealthyVersion,
            }, JsonSettings));
            return 0;
        }

        _output.WriteLine($"Installed: {(installed ? "yes" : "no")}");
        _output.WriteLine($"Current version: {current ?? "unknown (not installed)"}");
        _output.WriteLine($"Product version: {ProductInfo.InformationalVersion}");
        _output.WriteLine($"Update channel: {options.Channel}");
        _output.WriteLine($"Update mode: {mode.ToString().ToLowerInvariant()}");
        if (_offline)
        {
            _output.WriteLine("Offline policy: set; the update feed is never contacted");
        }

        _output.WriteLine($"Last update check: {(state.LastCheckUtc is { } last ? $"{last:yyyy-MM-dd HH:mm} UTC" : "never")}");
        if (state.ConsecutiveFailures > 0)
        {
            _output.WriteLine($"Consecutive failed checks: {state.ConsecutiveFailures} ({state.LastFailureReason})");
        }

        _output.WriteLine($"Last healthy version: {state.HealthyVersion ?? "none recorded"}");
        return 0;
    }

    /// <summary>
    /// The shared refusal path: offline policy, not an installed copy, or
    /// updates disabled by machine policy. A user's own manual or
    /// disabled preference only stops the background checks - an explicit
    /// command is the user asking - but an administrator's disabled
    /// policy wins.
    /// </summary>
    /// <param name="command">The command name, for the JSON output.</param>
    /// <param name="options">The parsed options.</param>
    /// <returns>The exit code, or null when the command may continue.</returns>
    private int? RefuseBlockedPolicy(string command, UpdateCliOptions options)
    {
        if (_offline)
        {
            Say(options,
                "The offline policy is set on this machine; the update feed is never contacted.",
                FailureJson(command, options, "the offline policy is set"));
            return 1;
        }

        if (!_updateService.IsInstalled)
        {
            Say(options,
                "This copy of EnJiin is not an installed application, so there is nothing to check, download or apply. Updates apply to installed copies.",
                FailureJson(command, options, "not an installed application"));
            return 4;
        }

        if (UpdateCoordinator.ResolveMode(_policyUpdateMode, null) == UpdateMode.Disabled)
        {
            Say(options,
                "Updates are disabled by machine policy.",
                FailureJson(command, options, "updates are disabled by machine policy"));
            return 1;
        }

        return null;
    }

    /// <summary>
    /// The shared outcome inspection after a check: feed failures, skips
    /// and an already-current copy are reported once, for both download
    /// and apply.
    /// </summary>
    /// <param name="command">The command name, for the JSON output.</param>
    /// <param name="options">The parsed options.</param>
    /// <param name="availability">What the check returned.</param>
    /// <returns>The exit code, or null when the command may continue.</returns>
    private int? InspectAvailability(string command, UpdateCliOptions options, UpdateAvailability availability)
    {
        if (availability.FailureReason is not null)
        {
            Say(options,
                $"Update feed unavailable: {availability.FailureReason}",
                FailureJson(command, options, availability.FailureReason));
            return 1;
        }

        if (availability.SkippedReason is not null)
        {
            Say(options,
                $"Update check skipped: {availability.SkippedReason}.",
                FailureJson(command, options, availability.SkippedReason));
            return 0;
        }

        if (!availability.UpdateAvailable)
        {
            Say(options,
                $"EnJiin {availability.CurrentVersion} is already up to date.",
                AvailabilityJson(command, options, availability));
            return 0;
        }

        return null;
    }

    /// <summary>
    /// The download progress reporter, or null in JSON mode where the
    /// only output is the final document.
    /// </summary>
    /// <param name="options">The parsed options.</param>
    /// <param name="version">The version being downloaded, for the line prefix.</param>
    /// <returns>A percentage callback, or null.</returns>
    private Action<int>? Progress(UpdateCliOptions options, string? version)
    {
        if (options.Json)
        {
            return null;
        }

        var last = -1;
        return percent =>
        {
            if (percent == last)
            {
                return;
            }

            last = percent;
            _output.Write($"\rDownloading {version}: {percent,3}%");
        };
    }

    private void FinishProgress(UpdateCliOptions options)
    {
        if (!options.Json)
        {
            _output.WriteLine();
        }
    }

    private void Say(UpdateCliOptions options, string human, object json)
    {
        if (options.Json)
        {
            _output.WriteLine(JsonSerializer.Serialize(json, JsonSettings));
        }
        else
        {
            _output.WriteLine(human);
        }
    }

    private object AvailabilityJson(string command, UpdateCliOptions options, UpdateAvailability availability)
    {
        return new
        {
            command,
            channel = options.Channel,
            installed = true,
            currentVersion = availability.CurrentVersion,
            updateAvailable = availability.UpdateAvailable,
            availableVersion = availability.AvailableVersion,
            isDowngrade = availability.IsDowngrade,
            pendingRestart = availability.PendingRestart,
            notes = availability.ReleaseNotes,
            reason = availability.FailureReason ?? availability.SkippedReason,
        };
    }

    private object FailureJson(string command, UpdateCliOptions options, string reason)
    {
        return new
        {
            command,
            channel = options.Channel,
            installed = _updateService.IsInstalled,
            currentVersion = _updateService.CurrentVersion,
            reason,
        };
    }
}
