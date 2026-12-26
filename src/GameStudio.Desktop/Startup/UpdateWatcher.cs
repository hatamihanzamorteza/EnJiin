using GameStudio.Application;
using Microsoft.Extensions.Logging;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Runs the update checks once the UI is visible and then periodically
/// (every 15 minutes the coordinator decides whether a check is due at
/// all). Everything runs on background tasks; results marshal to the UI
/// thread through the Avalonia dispatcher, and a failed or skipped
/// check never surfaces as an error - the coordinator's log line and
/// quiet backoff are the whole story. The banner callback is the only
/// user-visible effect, and only in prompt mode or after a download
/// failed in a way worth showing.
/// </summary>
public sealed class UpdateWatcher : IDisposable
{
    private readonly UpdateCoordinator _coordinator;
    private readonly Func<string?> _policyMode;
    private readonly Func<string?> _userMode;
    private readonly Func<string?> _policyChannel;
    private readonly Func<string?> _userChannel;
    private readonly Action<UpdateAvailability> _updateFound;
    private readonly ILogger? _logger;
    private readonly CancellationTokenSource _cancellation = new();
    private readonly Task _loop;

    /// <summary>
    /// Initializes and starts the watcher.
    /// </summary>
    /// <param name="coordinator">The update policy coordinator.</param>
    /// <param name="policyMode">Reads the machine policy's forced mode, when set.</param>
    /// <param name="userMode">Reads the user's update mode, when set.</param>
    /// <param name="policyChannel">Reads the machine policy's forced channel, when set.</param>
    /// <param name="userChannel">Reads the user's channel, when set.</param>
    /// <param name="updateFound">Invoked on the UI thread when a check found an update the user should see.</param>
    /// <param name="logger">Optional logger.</param>
    public UpdateWatcher(
        UpdateCoordinator coordinator,
        Func<string?> policyMode,
        Func<string?> userMode,
        Func<string?> policyChannel,
        Func<string?> userChannel,
        Action<UpdateAvailability> updateFound,
        ILogger? logger = null)
    {
        _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
        _policyMode = policyMode ?? (() => null);
        _userMode = userMode ?? (() => null);
        _policyChannel = policyChannel ?? (() => null);
        _userChannel = userChannel ?? (() => null);
        _updateFound = updateFound ?? (_ => { });
        _logger = logger;

        _loop = Task.Run(() => LoopAsync(_cancellation.Token));
    }

    /// <summary>
    /// Runs one check now, as if the interval elapsed - used for the
    /// manual "Check for updates" in the settings.
    /// </summary>
    /// <returns>The outcome of the check.</returns>
    public Task<UpdateOutcome> CheckNowAsync()
    {
        return _coordinator.CheckNowAsync(_policyMode(), _cancellation.Token);
    }

    /// <summary>
    /// The effective channel the update service should use: machine
    /// policy wins over the user's setting.
    /// </summary>
    internal static string EffectiveChannel(string? policyChannel, string? userChannel)
    {
        var channel = !string.IsNullOrWhiteSpace(policyChannel)
            ? policyChannel
            : !string.IsNullOrWhiteSpace(userChannel)
                ? userChannel
                : "Stable";
        return channel.Trim();
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        // The first check happens shortly after the UI is visible, so it
        // never delays startup; the delay also lets the app settle.
        await Task.Delay(TimeSpan.FromSeconds(20), cancellationToken).ConfigureAwait(false);

        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var mode = UpdateCoordinator.ResolveMode(_policyMode(), _userMode());
                var outcome = await _coordinator.RunScheduledCheckAsync(mode, cancellationToken).ConfigureAwait(false);
                Report(outcome);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // The check loop itself must never take the app down.
                _logger?.LogDebug("The scheduled update check failed: {Message}", ex.Message);
            }

            await Task.Delay(TimeSpan.FromMinutes(15), cancellationToken).ConfigureAwait(false);
        }
    }

    private void Report(UpdateOutcome outcome)
    {
        if (outcome.Availability.FailureReason is { } reason)
        {
            _logger?.LogDebug("Update check skipped or failed: {Reason}", reason);
            return;
        }

        if (outcome.Action is UpdateAction.NotifyUser or UpdateAction.AppliedOnExit
            && outcome.Availability.UpdateAvailable)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _updateFound(outcome.Availability));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _cancellation.Cancel();
        try
        {
            _loop.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException)
        {
            // The loop ended cancelled; nothing to report.
        }

        _cancellation.Dispose();
    }
}
