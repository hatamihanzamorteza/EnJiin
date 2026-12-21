using GameStudio.Platform.Policy;
using GameStudio.Platform.Storage;
using Xunit;

namespace GameStudio.Platform.Tests;

public sealed class StorageRootResolverTests
{
    private static readonly string Anchor = Path.Combine(Path.GetTempPath(), "enjiin-tests", "anchor");

    [Fact]
    public void Defaults_are_used_when_nothing_overrides_them()
    {
        var resolved = StorageRootResolver.Resolve(Anchor, BootstrapState.Empty, MachinePolicy.None);

        Assert.Equal(Path.Combine(Anchor, "state"), resolved.StateRoot);
        Assert.Equal(Path.Combine(Anchor, "components"), resolved.ComponentsRoot);
        Assert.Equal(StorageLocations.GetDefaultWorkspaceRoot(), resolved.WorkspaceRoot);
        Assert.Equal(StorageSource.Default, resolved.StateRootSource);
        Assert.Equal(StorageSource.Default, resolved.ComponentsRootSource);
        Assert.Equal(StorageSource.Default, resolved.WorkspaceRootSource);
    }

    [Fact]
    public void Bootstrap_values_beat_defaults()
    {
        var bootstrap = new BootstrapState(1, "/data/state", "/data/components", "/data/workspace");

        var resolved = StorageRootResolver.Resolve(Anchor, bootstrap, MachinePolicy.None);

        Assert.Equal("/data/state", resolved.StateRoot);
        Assert.Equal("/data/components", resolved.ComponentsRoot);
        Assert.Equal("/data/workspace", resolved.WorkspaceRoot);
        Assert.Equal(StorageSource.Bootstrap, resolved.StateRootSource);
    }

    [Fact]
    public void Environment_variables_beat_bootstrap()
    {
        var bootstrap = new BootstrapState(1, "/data/state", null, null);

        var resolved = StorageRootResolver.Resolve(
            Anchor,
            bootstrap,
            MachinePolicy.None,
            variable => variable == StorageRootResolver.StateRootVariable ? "/env/state" : null);

        Assert.Equal("/env/state", resolved.StateRoot);
        Assert.Equal(StorageSource.EnvironmentVariable, resolved.StateRootSource);
        Assert.Equal(Path.Combine(Anchor, "components"), resolved.ComponentsRoot);
    }

    [Fact]
    public void Policy_beats_everything()
    {
        var bootstrap = new BootstrapState(1, "/data/state", "/data/components", "/data/workspace");
        var policy = new MachinePolicy(
            1, null, null, null, null, null, null,
            StateRoot: "/policy/state",
            ComponentsRoot: null,
            WorkspaceRoot: null,
            PinnedComponents: null);

        var resolved = StorageRootResolver.Resolve(
            Anchor,
            bootstrap,
            policy,
            variable => variable == StorageRootResolver.StateRootVariable ? "/env/state" : null);

        Assert.Equal("/policy/state", resolved.StateRoot);
        Assert.Equal(StorageSource.Policy, resolved.StateRootSource);
        Assert.Equal(StorageSource.Bootstrap, resolved.ComponentsRootSource);
        Assert.Equal(StorageSource.Bootstrap, resolved.WorkspaceRootSource);
    }

    [Fact]
    public void Whitespace_overrides_are_ignored()
    {
        var bootstrap = new BootstrapState(1, "  ", null, null);

        var resolved = StorageRootResolver.Resolve(Anchor, bootstrap, MachinePolicy.None);

        Assert.Equal(StorageSource.Default, resolved.StateRootSource);
    }
}

public sealed class BootstrapStateTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Missing_file_loads_as_empty()
    {
        var state = BootstrapState.Load(_directory);

        Assert.Same(BootstrapState.Empty, state);
        Assert.Null(state.StateRoot);
    }

    [Fact]
    public void Save_then_load_round_trips()
    {
        var state = new BootstrapState(1, "/data/state", null, "/data/workspace");

        state.Save(_directory);
        var loaded = BootstrapState.Load(_directory);

        Assert.Equal(state, loaded);
    }

    [Fact]
    public void Save_is_atomic_no_temporary_file_remains()
    {
        var state = new BootstrapState(1, "/data/state", null, null);
        state.Save(_directory);

        Assert.False(File.Exists(BootstrapState.GetFilePath(_directory) + ".tmp"));
    }

    [Fact]
    public void Corrupt_file_loads_as_empty()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(BootstrapState.GetFilePath(_directory), "{ not json ");

        var state = BootstrapState.Load(_directory);

        Assert.Same(BootstrapState.Empty, state);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

public sealed class MachinePolicyTests
{
    [Fact]
    public void Policy_path_is_the_os_machine_location()
    {
        var path = MachinePolicy.GetPolicyFilePath();

        if (OperatingSystem.IsWindows())
        {
            Assert.EndsWith(Path.Combine("EnJiin", "policy.json"), path);
        }
        else if (OperatingSystem.IsMacOS())
        {
            Assert.Equal("/Library/Application Support/EnJiin/policy.json", path);
        }
        else
        {
            Assert.Equal("/etc/enjiin/policy.json", path);
        }
    }

    [Fact]
    public void Loading_without_a_file_returns_none()
    {
        // On a clean machine no policy file exists; when one does exist in
        // the test environment, the result must still deserialize.
        var policy = MachinePolicy.Load();

        Assert.NotNull(policy);
        if (!File.Exists(MachinePolicy.GetPolicyFilePath()))
        {
            Assert.Same(MachinePolicy.None, policy);
        }
    }
}
