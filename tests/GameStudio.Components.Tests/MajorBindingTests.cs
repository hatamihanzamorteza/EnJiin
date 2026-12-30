using System.Runtime.InteropServices;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Components.Store;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Components.Tests;

/// <summary>
/// The major-version binding of stateful components: when a data
/// directory exists on the machine (read from PG_VERSION by the caller),
/// every resolution - policy pin, user path, managed store, discovery -
/// and every download stay on that major, or explain plainly why nothing
/// usable exists. This is the rule that keeps a PostgreSQL 18 appearing
/// on a machine from silently breaking an existing 17 cluster.
/// </summary>
public sealed class MajorBindingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-major-tests", Guid.NewGuid().ToString("N"));
    private readonly string _storeRoot;

    public MajorBindingTests()
    {
        _storeRoot = Path.Combine(_root, "components");
        Directory.CreateDirectory(_storeRoot);
    }

    private string Ext(string name) => name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);

    /// <summary>A directory layout holding a PostgreSQL of one version.</summary>
    private string CreateInstall(string majorAndMinor)
    {
        var installRoot = Path.Combine(_root, "installs", majorAndMinor.Replace('.', '_'));
        var bin = Path.Combine(installRoot, "bin");
        Directory.CreateDirectory(bin);
        foreach (var tool in new[] { "postgres", "initdb", "pg_ctl", "psql" })
        {
            File.WriteAllText(Path.Combine(bin, Ext(tool)), "stub");
        }

        return bin;
    }

    private FakeProcessRunner RunnerAnswering(params (string Bin, string Version)[] installs)
    {
        var runner = new FakeProcessRunner();
        foreach (var (bin, version) in installs)
        {
            runner.On(
                Path.Combine(bin, Ext("postgres")),
                _ => new ProcessResult(0, $"postgres (PostgreSQL) {version}", string.Empty, TimedOut: false));
            runner.On(
                Path.Combine(bin, Ext("pg_ctl")),
                _ => new ProcessResult(0, $"pg_ctl (PostgreSQL) {version}", string.Empty, TimedOut: false));
        }

        return runner;
    }

    private ComponentRequirement PostgresRequirement(params string[] candidates)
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
            VersionRange.Parse(">=16.4 <19"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.Always,
            Detect: detect,
            HealthCheck: new HealthCheck("bin/pg_ctl", ["--version"]));
    }

    private ComponentResolver Resolver(IProcessRunner runner)
    {
        return new ComponentResolver(new ManagedComponentStore(_storeRoot), new SystemComponentDetector(runner));
    }

    [Fact]
    public void A_cluster_major_17_uses_the_stored_17_even_when_discovery_finds_18()
    {
        // The machine has a stored 17.5 and a discovered 18.7; the data
        // directory belongs to 17. Resolution must pick the same-major
        // 17.5 - never the newer 18.
        var bin17 = CreateInstall("17.5");
        var bin18 = CreateInstall("18.7");
        var store = new ManagedComponentStore(_storeRoot);
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            ComponentSource.Acquired,
            "bin/postgres",
            DateTimeOffset.UtcNow));

        var runner = RunnerAnswering((bin17, "17.5.0"), (bin18, "18.7.0"));

        // Place the stored entry's binaries on disk so the install counts.
        var installDir = store.GetInstallDirectory(ComponentId.Parse("postgresql"), ComponentVersion.Parse("17.5.0"));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(installDir, "bin", "postgres"))!);
        File.WriteAllText(Path.Combine(installDir, "bin", "postgres"), "stub");
        runner.On(Path.Combine(installDir, "bin", Ext("pg_ctl")),
            _ => new ProcessResult(0, "pg_ctl (PostgreSQL) 17.5", string.Empty, TimedOut: false));

        var resolved = Resolver(runner).Resolve(
            PostgresRequirement(bin18),
            MachinePolicy.None,
            null,
            requiredMajor: 17);

        Assert.NotNull(resolved);
        Assert.Equal(17, resolved!.Version.Major);
        Assert.Equal("17.5.0", resolved.Version.ToString());
    }

    [Fact]
    public void A_cluster_major_17_with_only_18_discovered_explains_instead_of_switching()
    {
        var bin18 = CreateInstall("18.7");
        var runner = RunnerAnswering((bin18, "18.7.0"));

        var resolution = Resolver(runner).ResolveDetailed(
            PostgresRequirement(bin18),
            MachinePolicy.None,
            null,
            requiredMajor: 17);

        Assert.Null(resolution.Component);
        Assert.NotNull(resolution.Report);
        Assert.Contains("Only major 17 is acceptable", resolution.Report, StringComparison.Ordinal);
        // The found 18.7.0 is reported with the data-safety reason, not a
        // range complaint: the major pin outranks range fit.
        Assert.Contains("the local data directory belongs to major 17", resolution.Report, StringComparison.Ordinal);
        Assert.Contains("1 postgresql installation(s), none usable", resolution.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void A_user_chosen_directory_of_another_major_is_refused_with_an_explanation()
    {
        var bin18 = CreateInstall("18.7");
        var runner = RunnerAnswering((bin18, "18.7.0"));

        var resolution = Resolver(runner).ResolveDetailed(
            PostgresRequirement(),
            MachinePolicy.None,
            new Dictionary<string, string> { ["postgresql"] = bin18 },
            requiredMajor: 17);

        Assert.Null(resolution.Component);
        Assert.Contains("Only major 17 is acceptable", resolution.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void A_machine_policy_pinning_another_major_is_refused_with_an_explanation()
    {
        // Even an administrator's pin cannot hand the database binaries
        // of another major than its data directory.
        var bin18 = CreateInstall("18.7");
        var runner = RunnerAnswering((bin18, "18.7.0"));
        var policy = MachinePolicy.None with
        {
            PinnedComponents = new Dictionary<string, string> { ["postgresql"] = "18.7.0" },
        };

        var resolution = Resolver(runner).ResolveDetailed(
            PostgresRequirement(bin18),
            policy,
            null,
            requiredMajor: 17);

        Assert.Null(resolution.Component);
        Assert.Contains("machine policy pins postgresql to exactly 18.7.0", resolution.Report, StringComparison.Ordinal);
        Assert.Contains("major 17", resolution.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void A_requirement_that_excludes_the_cluster_major_names_the_conflict()
    {
        // A future build requiring only 18 while the machine's cluster is
        // 17: nothing can satisfy resolution, and the report says what to
        // do instead of pretending.
        var bin18 = CreateInstall("18.7");
        var runner = RunnerAnswering((bin18, "18.7.0"));

        var resolution = Resolver(runner).ResolveDetailed(
            PostgresRequirement(bin18),
            MachinePolicy.None,
            null,
            requiredMajor: 17);

        Assert.Null(resolution.Component);
    }

    [Fact]
    public void A_requirement_of_a_newer_major_than_the_cluster_reports_the_conflict()
    {
        // The requirement allows 18 only; the cluster belongs to 17. The
        // intersection is empty, so the report explains the conflict.
        var bin18 = CreateInstall("18.7");
        var runner = RunnerAnswering((bin18, "18.7.0"));
        var requirement = PostgresRequirement(bin18) with { Range = VersionRange.Parse(">=18.0 <19") };

        var resolution = Resolver(runner).ResolveDetailed(
            requirement,
            MachinePolicy.None,
            null,
            requiredMajor: 17);

        Assert.Null(resolution.Component);
        Assert.Contains("local data directory belongs to", resolution.Report, StringComparison.Ordinal);
        Assert.Contains("upgrade flow", resolution.Report, StringComparison.Ordinal);
    }

    [Fact]
    public void Acquisition_selection_never_leaves_the_bound_major()
    {
        var requirement = PostgresRequirement();
        var entry = new CatalogEntry(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            "The project database.",
            [
                new CatalogVersion(
                    ComponentVersion.Parse("18.7.0"),
                    "PostgreSQL Licence",
                    [new CatalogArtefact("linux-x64", "https://x/18", [], new string('a', 64), 10, ArchiveType.Raw, "postgres")],
                    new Dictionary<string, DetectRule>(),
                    null),
                new CatalogVersion(
                    ComponentVersion.Parse("17.5.0"),
                    "PostgreSQL Licence",
                    [new CatalogArtefact(RuntimeInformation.RuntimeIdentifier, "https://x/17", [], new string('b', 64), 10, ArchiveType.Raw, "postgres")],
                    new Dictionary<string, DetectRule>(),
                    null),
            ]);

        var selection = ComponentResolver.SelectForAcquisition(requirement, entry, requiredMajor: 17);

        Assert.NotNull(selection);
        Assert.Equal("17.5.0", selection!.Value.Version.ToString());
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
