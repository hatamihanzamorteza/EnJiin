using GameStudio.Desktop.Startup;
using GameStudio.Platform.Locks;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// F4: the wake-up signal the second instance writes is consumed by the
/// primary instance and surfaces as a callback - the seam that brings the
/// running window to the front. The poller is tested with the real
/// single-instance guard and a synchronous UI delegate, so the signalling
/// path from file to callback is exercised end to end. The final hop (the
/// Avalonia window activation) is a two-line UI-thread call covered by the
/// manual check in docs/qa/phase2-e2e.md.
/// </summary>
public sealed class ActivationSignalPollerTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "enjiin-activation-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task A_written_signal_invokes_the_callback()
    {
        using var guard = SingleInstanceGuard.TryAcquire(_directory);
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var poller = new ActivationSignalPoller(
            () => SingleInstanceGuard.ConsumeActivationSignal(_directory),
            () => raised.TrySetResult(),
            postToUi: action => action(),
            interval: TimeSpan.FromMilliseconds(25));

        // The second instance's hand-off: it writes the wake-up file and
        // exits; the primary instance's poller must pick it up.
        guard.SignalExistingInstance(_directory);

        var finished = await Task.WhenAny(raised.Task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Same(raised.Task, finished);

        // Consumed exactly once: the file is gone, later ticks do nothing.
        Assert.False(SingleInstanceGuard.ConsumeActivationSignal(_directory));
    }

    [Fact]
    public async Task No_signal_means_no_callback()
    {
        using var guard = SingleInstanceGuard.TryAcquire(_directory);
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var poller = new ActivationSignalPoller(
            () => SingleInstanceGuard.ConsumeActivationSignal(_directory),
            () => raised.TrySetResult(),
            postToUi: action => action(),
            interval: TimeSpan.FromMilliseconds(25));

        var finished = await Task.WhenAny(raised.Task, Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));
        Assert.NotSame(raised.Task, finished);
    }

    [Fact]
    public async Task A_disposed_poller_stops_polling()
    {
        using var guard = SingleInstanceGuard.TryAcquire(_directory);
        var raised = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var poller = new ActivationSignalPoller(
            () => SingleInstanceGuard.ConsumeActivationSignal(_directory),
            () => raised.TrySetResult(),
            postToUi: action => action(),
            interval: TimeSpan.FromMilliseconds(25));
        poller.Dispose();

        guard.SignalExistingInstance(_directory);

        var finished = await Task.WhenAny(raised.Task, Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken));
        Assert.NotSame(raised.Task, finished);
    }

    [Fact]
    public async Task Repeated_signals_raise_the_callback_each_time()
    {
        using var guard = SingleInstanceGuard.TryAcquire(_directory);
        var count = 0;

        using var poller = new ActivationSignalPoller(
            () => SingleInstanceGuard.ConsumeActivationSignal(_directory),
            () => Interlocked.Increment(ref count),
            postToUi: action => action(),
            interval: TimeSpan.FromMilliseconds(25));

        guard.SignalExistingInstance(_directory);
        await WaitForAsync(() => Volatile.Read(ref count) >= 1);

        guard.SignalExistingInstance(_directory);
        await WaitForAsync(() => Volatile.Read(ref count) >= 2);

        Assert.Equal(2, count);
    }

    private static async Task WaitForAsync(Func<bool> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (!condition() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(25);
        }

        Assert.True(condition(), "The condition was not met within the timeout.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Temp leftovers are acceptable in a test run.
        }
    }
}
