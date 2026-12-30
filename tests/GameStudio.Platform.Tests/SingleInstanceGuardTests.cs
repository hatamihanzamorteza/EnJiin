using GameStudio.Platform.Locks;
using Xunit;

namespace GameStudio.Platform.Tests;

public sealed class SingleInstanceGuardTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void First_guard_is_primary()
    {
        using var guard = SingleInstanceGuard.TryAcquire(_directory);

        Assert.True(guard.IsPrimary);
    }

    [Fact]
    public void Different_lock_directories_do_not_contend()
    {
        // One instance per state anchor, like the non-Windows file lock
        // always promised: two anchors, two primaries. On the fixed
        // mutex name this failed on Windows whenever any other process
        // on the machine held the slot - which is how two parallel
        // test hosts of the same suite failed each other's guard tests
        // on the runners.
        using var first = SingleInstanceGuard.TryAcquire(Path.Combine(_directory, "one"));
        using var second = SingleInstanceGuard.TryAcquire(Path.Combine(_directory, "two"));

        Assert.True(first.IsPrimary);
        Assert.True(second.IsPrimary);
    }

    [Fact]
    public void Second_guard_is_not_primary()
    {
        using var first = SingleInstanceGuard.TryAcquire(_directory);
        using var second = SingleInstanceGuard.TryAcquire(_directory);

        Assert.True(first.IsPrimary);
        Assert.False(second.IsPrimary);
    }

    [Fact]
    public void Guard_is_reacquirable_after_dispose()
    {
        var first = SingleInstanceGuard.TryAcquire(_directory);
        Assert.True(first.IsPrimary);
        first.Dispose();

        using var second = SingleInstanceGuard.TryAcquire(_directory);
        Assert.True(second.IsPrimary);
    }

    [Fact]
    public void Activation_signal_is_consumed_once()
    {
        using var guard = SingleInstanceGuard.TryAcquire(_directory);
        Assert.False(SingleInstanceGuard.ConsumeActivationSignal(_directory));

        guard.SignalExistingInstance(_directory);
        Assert.True(SingleInstanceGuard.ConsumeActivationSignal(_directory));
        Assert.False(SingleInstanceGuard.ConsumeActivationSignal(_directory));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
