using GameStudio.Application;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Components.Store;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Infrastructure.Components;
using GameStudio.Infrastructure.Database;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The F1 integration matrix: a PostgreSQL that reaches the provisioner
/// from every origin - discovered on the PATH, discovered in a candidate
/// directory, user-chosen install root, user-chosen bin directory, and
/// managed-store install - provisions the private cluster with the
/// correct bin directory and never a doubled <c>bin/bin</c> path. The
/// process runner is scripted: it stands in for initdb, pg_ctl and psql,
/// and records the executable paths it was called with.
/// </summary>
public class ProvisionerLocationContractTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-location-tests", Guid.NewGuid().ToString("N"));
    private readonly InMemorySecretStore _secrets = new();

    private string Ext(string name) => name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);

    /// <summary>
    /// Creates a full PostgreSQL installation layout: an install root
    /// whose bin directory holds the server and all tools.
    /// </summary>
    private string CreateInstallLayout(params string[] segments)
    {
        var installRoot = Path.Combine(new[] { _root }.Concat(segments).ToArray());
        var bin = Path.Combine(installRoot, "bin");
        Directory.CreateDirectory(bin);
        foreach (var tool in new[] { "postgres", "initdb", "pg_ctl", "psql" })
        {
            File.WriteAllText(Path.Combine(bin, Ext(tool)), "stub");
        }

        return installRoot;
    }

    /// <summary>
    /// Creates a flat layout (the PATH shape): every tool directly in the
    /// directory.
    /// </summary>
    private string CreateFlatLayout(params string[] segments)
    {
        var directory = Path.Combine(new[] { _root }.Concat(segments).ToArray());
        Directory.CreateDirectory(directory);
        foreach (var tool in new[] { "postgres", "initdb", "pg_ctl", "psql" })
        {
            File.WriteAllText(Path.Combine(directory, Ext(tool)), "stub");
        }

        return directory;
    }

    /// <summary>
    /// Scripts a process runner: the version probe answers 17.5, and
    /// initdb, pg_ctl and psql succeed and record their executables.
    /// </summary>
    private static ScriptedTools ScriptTools(string binDirectory, string stateRoot)
    {
        var tools = new ScriptedTools();
        var postgres = Path.Combine(binDirectory, "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        tools.Runner.On(postgres, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.5", string.Empty, TimedOut: false));
        foreach (var tool in new[] { "initdb", "pg_ctl", "psql" })
        {
            var path = Path.Combine(binDirectory, tool + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
            tools.Runner.On(path, args =>
            {
                tools.Executed.Add(path);
                if (tool == "initdb")
                {
                    Directory.CreateDirectory(Path.Combine(stateRoot, "database", "cluster"));
                    File.WriteAllText(Path.Combine(stateRoot, "database", "cluster", "PG_VERSION"), "17");
                }

                return tool == "psql" && args.Contains("-tAc")
                    ? new ProcessResult(0, " 1", string.Empty, TimedOut: false)
                    : new ProcessResult(0, "ok", string.Empty, TimedOut: false);
            });
        }

        return tools;
    }

    private sealed class ScriptedTools
    {
        public FakeProcessRunner Runner { get; } = new();

        public List<string> Executed { get; } = [];
    }

    /// <summary>
    /// A manifest requirement pointing at the given candidate directories,
    /// mirroring the shipped postgresql requirement including its health
    /// check.
    /// </summary>
    private static ComponentRequirement PostgresRequirement(params string[] candidates)
    {
        var rule = new DetectRule("postgres", candidates, ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)");
        var detect = new Dictionary<string, DetectRule>(StringComparer.Ordinal)
        {
            ["windows"] = rule,
            ["linux"] = rule,
            ["osx"] = rule,
        };

        return new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=17.0 <18"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.Always,
            Detect: detect,
            HealthCheck: new HealthCheck("bin/pg_ctl", ["--version"]));
    }

    private async Task<ProvisionedDatabase> ProvisionFromStatusesAsync(
        ComponentRequirement requirement,
        IReadOnlyDictionary<string, string>? userPaths,
        ScriptedTools tools,
        string stateRoot)
    {
        var service = new ComponentService(
            RequirementsManifest.Create(requirement),
            _ => Task.FromResult<CatalogDocument?>(null),
            new Ed25519CatalogVerifier(new string('a', 64)),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            tools.Runner,
            userPaths: userPaths);

        var statuses = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);
        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.NotNull(status.BinDirectory);

        var provisioner = new ManagedPostgresProvisioner(
            stateRoot,
            () => new ComponentLocation(status.Id, status.Path!, status.BinDirectory!),
            _secrets,
            tools.Runner);
        return await provisioner.ProvisionAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_postgresql_discovered_on_the_path_reaches_a_working_provisioner()
    {
        var flat = CreateFlatLayout("on-path");
        var stateRoot = Path.Combine(_root, "state-path");
        var tools = ScriptTools(flat, stateRoot);

        // Two test classes in this assembly mutate the process PATH;
        // they serialize on the shared gate instead of racing (xunit
        // runs classes in parallel).
        await EnvPathGate.Lock.WaitAsync();
        try
        {
            var original = Environment.GetEnvironmentVariable("PATH");
            Environment.SetEnvironmentVariable("PATH", flat);
            try
            {
                var provisioned = await ProvisionFromStatusesAsync(PostgresRequirement(), null, tools, stateRoot);

                Assert.Contains("127.0.0.1", provisioned.ConnectionString);
                Assert.All(tools.Executed, path => Assert.StartsWith(flat, path, StringComparison.OrdinalIgnoreCase));
                Assert.DoesNotContain(Path.Combine(flat, "bin"), tools.Executed[0], StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Environment.SetEnvironmentVariable("PATH", original);
            }
        }
        finally
        {
            EnvPathGate.Lock.Release();
        }
    }

    [Fact]
    public async Task A_postgresql_discovered_in_a_candidate_directory_reaches_a_working_provisioner()
    {
        var installRoot = CreateInstallLayout("candidate", "PostgreSQL", "17");
        var stateRoot = Path.Combine(_root, "state-candidate");
        var tools = ScriptTools(Path.Combine(installRoot, "bin"), stateRoot);

        var provisioned = await ProvisionFromStatusesAsync(
            PostgresRequirement(Path.Combine(installRoot, "bin")), null, tools, stateRoot);

        Assert.Contains("127.0.0.1", provisioned.ConnectionString);
        Assert.All(tools.Executed, path =>
            Assert.StartsWith(Path.Combine(installRoot, "bin"), path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_user_chosen_install_root_reaches_a_working_provisioner()
    {
        var installRoot = CreateInstallLayout("user-choice-root");
        var stateRoot = Path.Combine(_root, "state-user-root");
        var tools = ScriptTools(Path.Combine(installRoot, "bin"), stateRoot);

        var provisioned = await ProvisionFromStatusesAsync(
            PostgresRequirement(),
            new Dictionary<string, string> { ["postgresql"] = installRoot },
            tools,
            stateRoot);

        Assert.Contains("127.0.0.1", provisioned.ConnectionString);
        Assert.All(tools.Executed, path =>
            Assert.StartsWith(Path.Combine(installRoot, "bin"), path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_user_chosen_bin_directory_reaches_a_working_provisioner()
    {
        var installRoot = CreateInstallLayout("user-choice-bin");
        var stateRoot = Path.Combine(_root, "state-user-bin");
        var tools = ScriptTools(Path.Combine(installRoot, "bin"), stateRoot);

        var provisioned = await ProvisionFromStatusesAsync(
            PostgresRequirement(),
            new Dictionary<string, string> { ["postgresql"] = Path.Combine(installRoot, "bin") },
            tools,
            stateRoot);

        Assert.Contains("127.0.0.1", provisioned.ConnectionString);
        Assert.All(tools.Executed, path =>
            Assert.StartsWith(Path.Combine(installRoot, "bin"), path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_managed_store_install_reaches_a_working_provisioner()
    {
        var componentsRoot = Path.Combine(_root, "components");
        var store = new ManagedComponentStore(componentsRoot);
        var version = ComponentVersion.Parse("17.5.0");
        var installRoot = store.GetInstallDirectory(ComponentId.Parse("postgresql"), version);
        Directory.CreateDirectory(Path.Combine(installRoot, "bin"));
        foreach (var tool in new[] { "postgres", "initdb", "pg_ctl", "psql" })
        {
            File.WriteAllText(Path.Combine(installRoot, "bin", Ext(tool)), "stub");
        }

        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"), version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));

        var stateRoot = Path.Combine(_root, "state-store");
        var tools = ScriptTools(Path.Combine(installRoot, "bin"), stateRoot);

        // The managed store outranks discovery, so no candidates needed.
        var service = new ComponentService(
            RequirementsManifest.Create(PostgresRequirement()),
            _ => Task.FromResult<CatalogDocument?>(null),
            new Ed25519CatalogVerifier(new string('a', 64)),
            componentsRoot,
            MachinePolicy.None,
            tools.Runner);

        var statuses = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);
        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal(installRoot, status.Path, StringComparer.OrdinalIgnoreCase);

        var provisioner = new ManagedPostgresProvisioner(
            stateRoot,
            () => new ComponentLocation(status.Id, status.Path!, status.BinDirectory!),
            _secrets,
            tools.Runner);
        var provisioned = await provisioner.ProvisionAsync(CancellationToken.None);

        Assert.Contains("127.0.0.1", provisioned.ConnectionString);
        Assert.All(tools.Executed, path =>
            Assert.StartsWith(Path.Combine(installRoot, "bin"), path, StringComparison.OrdinalIgnoreCase));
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
}

/// <summary>
/// Serializes the tests that mutate the process PATH environment
/// variable; xunit runs test classes in parallel inside one process.
/// </summary>
internal static class EnvPathGate
{
    public static readonly SemaphoreSlim Lock = new(1, 1);
}
