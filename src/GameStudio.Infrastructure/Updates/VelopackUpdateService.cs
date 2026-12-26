using GameStudio.Application;
using Microsoft.Extensions.Logging;
using Velopack;
using Velopack.Exceptions;
using Velopack.Sources;

namespace GameStudio.Infrastructure.Updates;

/// <summary>
/// The Velopack adapter for <see cref="IUpdateService"/>. This is the
/// only place in the codebase that knows Velopack's types; the
/// application layer stays free of it (enforced by the architecture
/// tests). Feed selection (ADR 0009):
///
/// - Default: GitHub Releases of this repository, unauthenticated - a
///   404/403 answer while the repository is private means "feed
///   unavailable" and fails quietly, with no credential prompt and no
///   retry storm (the coordinator backs off).
/// - <c>policy.UpdateFeedUrl</c> overrides it: an http(s) URL becomes a
///   <see cref="SimpleWebSource"/>, a local path a
///   <see cref="SimpleFileSource"/> (FakeFeed and tests).
///
/// The channel names line up with the release pipeline: stable releases
/// carry <c>releases.{os}.json</c> (Velopack's release index), beta
/// releases <c>releases.{os}-beta.json</c>, nightly releases
/// <c>releases.{os}-nightly.json</c>; Velopack merges the
/// feeds of every release that has the channel's file, so each channel
/// only ever sees its own releases.
/// </summary>
public sealed class VelopackUpdateService : IUpdateService
{
    /// <summary>The GitHub repository whose Releases are the default feed.</summary>
    public const string DefaultFeedRepository = "https://github.com/hatamihanzamorteza/EnJiin";

    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(20);

    private readonly Lazy<UpdateManager?> _manager;
    private readonly ILogger? _logger;

    /// <summary>
    /// Initializes the service.
    /// </summary>
    /// <param name="channel">The user or policy channel: Stable, Beta or Nightly.</param>
    /// <param name="feedOverride">The machine policy's feed override (URL or local path), when set.</param>
    /// <param name="offline">True when the offline policy forbids network access.</param>
    /// <param name="logger">Optional logger for quiet failures.</param>
    public VelopackUpdateService(string channel, string? feedOverride = null, bool offline = false, ILogger? logger = null)
    {
        _manager = new Lazy<UpdateManager?>(() => CreateManager(channel, feedOverride, offline));
        _logger = logger;
    }

    /// <inheritdoc />
    public bool IsInstalled => Manager?.IsInstalled ?? false;

    /// <inheritdoc />
    public string? CurrentVersion => Manager?.CurrentVersion?.ToString();

    private UpdateManager? Manager => _manager.Value;

    /// <summary>
    /// The base channel of this build, encoding OS, architecture and
    /// variant, matching what release.yml packs: <c>win</c> (x64
    /// framework-dependent, the primary), <c>win-sc</c> (x64
    /// self-contained), <c>win-arm64</c> (self-contained, experimental),
    /// <c>linux</c> (x64 self-contained), <c>osx</c> (x64) and
    /// <c>osx-arm64</c> (both self-contained). A build only ever updates
    /// within its own variant - a self-contained install never feeds from
    /// the framework-dependent channel (ADR 0008).
    /// </summary>
    internal static string BaseChannel()
    {
        if (OperatingSystem.IsWindows())
        {
            if (System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier == "win-arm64")
            {
                return "win-arm64";
            }

            return IsSelfContained() ? "win-sc" : "win";
        }

        if (OperatingSystem.IsMacOS())
        {
            return System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier == "osx-arm64"
                ? "osx-arm64"
                : "osx";
        }

        return "linux";
    }

    /// <summary>
    /// The variant a client checks for a Stable/Beta/Nightly selection:
    /// the base channel plus the release-channel suffix.
    /// </summary>
    internal static string ChannelName(string channel)
    {
        var suffix = channel.Trim().ToLowerInvariant() switch
        {
            "beta" => "-beta",
            "nightly" => "-nightly",
            _ => string.Empty,
        };
        return BaseChannel() + suffix;
    }

    /// <summary>
    /// A self-contained build ships the CLR next to the executable; a
    /// framework-dependent one does not.
    /// </summary>
    private static bool IsSelfContained()
    {
        var clr = OperatingSystem.IsWindows()
            ? "coreclr.dll"
            : OperatingSystem.IsMacOS() ? "libcoreclr.dylib" : "libcoreclr.so";
        return File.Exists(Path.Combine(AppContext.BaseDirectory, clr));
    }

    /// <inheritdoc />
    public async Task<UpdateAvailability> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        var manager = Manager;
        if (manager is null || !manager.IsInstalled)
        {
            return UpdateAvailability.Skipped("not an installed run");
        }

        if (manager.UpdatePendingRestart is not null)
        {
            return PendingRestart(manager);
        }

        try
        {
            // CheckForUpdatesAsync takes no cancellation token; the wait
            // below bounds it with the short timeout so a dead feed
            // cannot hang the background check.
            var update = await manager.CheckForUpdatesAsync()
                .WaitAsync(CheckTimeout, cancellationToken)
                .ConfigureAwait(false);

            if (update is null)
            {
                return Healthy(manager, updateAvailable: false);
            }

            var target = update.TargetFullRelease;
            return new UpdateAvailability(
                Checked: true,
                IsInstalled: true,
                UpdateAvailable: true,
                CurrentVersion: manager.CurrentVersion?.ToString(),
                AvailableVersion: target.Version?.ToString(),
                ReleaseNotes: target.NotesMarkdown,
                IsDowngrade: update.IsDowngrade,
                PendingRestart: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // The feed is unavailable (private repository 404/403, no
            // network, timeout): quiet, never fatal, no credentials.
            _logger?.LogDebug("The update check failed quietly: {Message}", ex.Message);
            return UpdateAvailability.Failed(Reason(ex));
        }
    }

    /// <inheritdoc />
    public async Task<bool> DownloadUpdateAsync(Action<int>? progress, CancellationToken cancellationToken)
    {
        var manager = Manager;
        if (manager is null || !manager.IsInstalled)
        {
            return false;
        }

        try
        {
            var update = await manager.CheckForUpdatesAsync()
                .WaitAsync(CheckTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (update is null)
            {
                return false;
            }

            await manager.DownloadUpdatesAsync(update, progress, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            // Download failures surface to the caller as "not ready";
            // the coordinator's next scheduled check retries.
            _logger?.LogDebug("The update download did not complete: {Message}", ex.Message);
            return false;
        }
    }

    /// <inheritdoc />
    public void ApplyAndRestart()
    {
        var manager = Manager;
        if (manager is null || !manager.IsInstalled)
        {
            return;
        }

        manager.WaitExitThenApplyUpdates(null, silent: true, restart: true);
    }

    /// <inheritdoc />
    public void ApplyOnExit()
    {
        var manager = Manager;
        if (manager is null || !manager.IsInstalled)
        {
            return;
        }

        manager.WaitExitThenApplyUpdates(null, silent: true, restart: false);
    }

    private static UpdateManager? CreateManager(string channel, string? feedOverride, bool offline)
    {
        if (offline)
        {
            return null;
        }

        Velopack.Sources.IUpdateSource source;
        if (!string.IsNullOrWhiteSpace(feedOverride))
        {
            if (feedOverride!.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || feedOverride.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                source = new SimpleWebSource(feedOverride);
            }
            else
            {
                var directory = new DirectoryInfo(feedOverride);
                if (!directory.Exists)
                {
                    return null;
                }

                source = new SimpleFileSource(directory);
            }
        }
        else
        {
            var name = ChannelName(channel);
            // Anything other than the stable variant channel reads
            // GitHub prereleases.
            var prerelease = name != BaseChannel();
            source = new GithubSource(DefaultFeedRepository, accessToken: null, prerelease);
        }

        var options = new UpdateOptions
        {
            // Downgrades are never applied from the feed; the minimum
            // supported version is enforced by the coordinator.
            AllowVersionDowngrade = false,
            ExplicitChannel = ChannelName(channel),
        };

        try
        {
            return new UpdateManager(source, options);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Velopack.Exceptions.NotInstalledException)
        {
            // Not installed (development run) or VelopackApp.Run() has not
            // set a locator: update logic is off for this run.
            return null;
        }
    }

    private static UpdateAvailability Healthy(UpdateManager manager, bool updateAvailable)
    {
        return new UpdateAvailability(
            Checked: true,
            IsInstalled: true,
            UpdateAvailable: updateAvailable,
            CurrentVersion: manager.CurrentVersion?.ToString(),
            AvailableVersion: null,
            ReleaseNotes: null,
            IsDowngrade: false,
            PendingRestart: false);
    }

    private static UpdateAvailability PendingRestart(UpdateManager manager)
    {
        return new UpdateAvailability(
            Checked: true,
            IsInstalled: true,
            UpdateAvailable: true,
            CurrentVersion: manager.CurrentVersion?.ToString(),
            AvailableVersion: manager.UpdatePendingRestart?.Version?.ToString(),
            ReleaseNotes: manager.UpdatePendingRestart?.NotesMarkdown,
            IsDowngrade: false,
            PendingRestart: true);
    }

    private static string Reason(Exception ex)
    {
        var message = ex.Message?.Trim() ?? ex.GetType().Name;
        return message.Length == 0 ? ex.GetType().Name : message;
    }
}
