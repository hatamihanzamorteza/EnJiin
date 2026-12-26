using GameStudio.Application;
using GameStudio.Infrastructure.Updates;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The persisted update state: JSON round-trip, missing-file default,
/// corrupted-file default, and the health tracker's crash detection
/// (a version that launched but never reached healthy).
/// </summary>
public class UpdateStateStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-update-state-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void A_missing_file_loads_a_fresh_state()
    {
        var store = new UpdateStateStore(_root);

        var state = store.Load();

        Assert.Null(state.LastCheckUtc);
        Assert.Equal(0, state.ConsecutiveFailures);
    }

    [Fact]
    public void The_state_round_trips()
    {
        var store = new UpdateStateStore(_root);
        var saved = new UpdateStateRecord(
            LastCheckUtc: new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero),
            ConsecutiveFailures: 2,
            LastFailureReason: "feed unreachable",
            LaunchingVersion: "1.2.0",
            LaunchingSinceUtc: new DateTimeOffset(2026, 12, 22, 13, 0, 0, TimeSpan.Zero),
            HealthyVersion: "1.1.0",
            HealthySinceUtc: new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));

        store.Save(saved);
        var loaded = store.Load();

        Assert.Equal(saved, loaded);
    }

    [Fact]
    public void A_corrupted_file_loads_a_fresh_state()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "update-state.json"), "not json at all");
        var store = new UpdateStateStore(_root);

        var state = store.Load();

        Assert.Null(state.LastCheckUtc);
    }

    [Fact]
    public void BeginLaunch_detects_a_version_that_never_became_healthy()
    {
        var memory = new MemoryStore();
        var tracker = new UpdateHealthTracker(memory);

        // Version 1.2.0 launches and crashes before the healthy mark.
        tracker.BeginLaunch("1.2.0");
        // 1.3.0 launches next.
        var unhealthy = tracker.BeginLaunch("1.3.0");

        Assert.Equal("1.2.0", unhealthy);
    }

    [Fact]
    public void A_healthy_version_is_not_reported_as_unhealthy()
    {
        var memory = new MemoryStore();
        var tracker = new UpdateHealthTracker(memory);

        tracker.BeginLaunch("1.2.0");
        tracker.MarkHealthy("1.2.0");

        Assert.Null(tracker.BeginLaunch("1.3.0"));
    }

    [Fact]
    public void Repeated_launches_of_the_healthy_version_are_not_unhealthy()
    {
        var memory = new MemoryStore();
        var tracker = new UpdateHealthTracker(memory);

        tracker.BeginLaunch("1.2.0");
        tracker.MarkHealthy("1.2.0");
        tracker.BeginLaunch("1.2.0");

        Assert.Null(tracker.BeginLaunch("1.2.0"));
        Assert.Equal("1.2.0", memory.Record.HealthyVersion);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Temp leftovers are acceptable in a test run.
        }
    }

    private sealed class MemoryStore : IUpdateStateStore
    {
        public UpdateStateRecord Record { get; set; } = new();

        public UpdateStateRecord Load() => Record;

        public void Save(UpdateStateRecord state) => Record = state;
    }
}
