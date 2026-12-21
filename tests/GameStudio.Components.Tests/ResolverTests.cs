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

public class ComponentResolverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-resolver-tests", Guid.NewGuid().ToString("N"));

    private readonly ComponentRequirement _requirement = new(
        ComponentId.Parse("postgresql"),
        ComponentKind.Service,
        VersionRange.Parse(">=16.4 <18"),
        Required: true,
        Description: "The project database.");

    private CatalogEntry CatalogEntry(params (string Version, string Pattern)[] versions)
    {
        var catalogVersions = versions.Select(pair => new CatalogVersion(
            ComponentVersion.Parse(pair.Version),
            "PostgreSQL Licence",
            [LinuxArtefact()],
            new Dictionary<string, DetectRule>(StringComparer.Ordinal)
            {
                ["linux"] = new DetectRule(
                    "postgres",
                    [Path.Combine(_root, "system-postgres", "bin")],
                    ["--version"],
                    pair.Pattern),
            },
            HealthCheck: null)).ToList();

        return new CatalogEntry(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            "Database engine",
            catalogVersions);
    }

    private static CatalogArtefact LinuxArtefact()
    {
        return new CatalogArtefact(
            "linux-x64",
            "https://downloads.example/postgres.tar.gz",
            [],
            new string('a', 64),
            1024,
            ArchiveType.TarGz,
            "bin/postgres");
    }

    private ComponentResolver NewResolver(ManagedComponentStore store, ISystemComponentDetector detector)
    {
        return new ComponentResolver(store, detector);
    }

    private static FakeProcessRunner RunnerFor(string executable, string output, int exitCode = 0)
    {
        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(exitCode, output, string.Empty, TimedOut: false));
        return runner;
    }

    [Fact]
    public void A_machine_policy_pin_outranks_everything_else()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var version = ComponentVersion.Parse("17.0.0");
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"), version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
        Directory.CreateDirectory(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version));

        var pinned = new MachinePolicy(
            null, null, null, null, null, null, null, null, null, null,
            new Dictionary<string, string> { ["postgresql"] = "16.6.1" });

        var detector = new FakeDetector(ComponentVersion.Parse("16.6.1"));
        var resolver = NewResolver(store, detector);

        var resolved = resolver.Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), pinned, null);

        // The pinned version 16.6.1 is not in the managed store; discovery
        // must be consulted for exactly that version, even though 17.0.0
        // sits in the store and matches the range.
        Assert.NotNull(resolved);
        Assert.Equal(ComponentVersion.Parse("16.6.1"), resolved!.Version);
        Assert.Equal(ComponentOrigin.External, resolved.Origin);
        Assert.Contains("Pinned to 16.6.1", resolved.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void A_policy_pin_of_a_missing_version_needs_acquisition()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var detector = new FakeDetector(null);
        var pinned = new MachinePolicy(
            null, null, null, null, null, null, null, null, null, null,
            new Dictionary<string, string> { ["postgresql"] = "17.1.0" });

        var resolved = NewResolver(store, detector).Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), pinned, null);

        Assert.Null(resolved);
    }

    [Fact]
    public void A_user_chosen_path_outranks_the_store_and_the_system()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var version = ComponentVersion.Parse("17.0.0");
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"), version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
        Directory.CreateDirectory(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version));

        var userPaths = new Dictionary<string, string> { ["postgresql"] = Path.Combine(_root, "user-postgres") };
        var detector = new FakeDetector(ComponentVersion.Parse("16.4.2"));
        var resolver = NewResolver(store, detector);

        var resolved = resolver.Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), MachinePolicy.None, userPaths);

        Assert.NotNull(resolved);
        Assert.Equal(ComponentVersion.Parse("16.4.2"), resolved!.Version);
        Assert.Equal(ComponentOrigin.External, resolved.Origin);
        Assert.Contains("Configured path", resolved.Note, StringComparison.Ordinal);
    }

    [Fact]
    public void The_managed_store_outranks_system_discovery()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var version = ComponentVersion.Parse("17.0.0");
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"), version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
        Directory.CreateDirectory(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version));

        var detector = new FakeDetector(ComponentVersion.Parse("16.9.0"));
        var resolved = NewResolver(store, detector).Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(version, resolved!.Version);
        Assert.Equal(ComponentOrigin.Managed, resolved.Origin);
    }

    [Fact]
    public void System_discovery_is_used_when_store_and_user_paths_miss()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var detector = new FakeDetector(ComponentVersion.Parse("16.9.1"));

        var resolved = NewResolver(store, detector).Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(ComponentVersion.Parse("16.9.1"), resolved!.Version);
        Assert.Equal(ComponentOrigin.External, resolved.Origin);
    }

    [Fact]
    public void Nothing_resolves_when_every_source_misses()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var resolved = NewResolver(store, new FakeDetector(null))
            .Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), MachinePolicy.None, null);

        Assert.Null(resolved);
    }

    [Fact]
    public void The_store_ignores_versions_outside_the_required_range()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var old = ComponentVersion.Parse("15.0.0");
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"), old, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
        Directory.CreateDirectory(store.GetInstallDirectory(ComponentId.Parse("postgresql"), old));

        var resolved = NewResolver(store, new FakeDetector(null))
            .Resolve(_requirement, CatalogEntry(("17.5.0", "postgres")), MachinePolicy.None, null);

        Assert.Null(resolved);
    }

    [Fact]
    public void SelectForAcquisition_returns_the_highest_version_in_range_with_a_platform_artefact()
    {
        var entry = CatalogEntry(
            ("16.4.0", "postgres"),
            ("17.5.0", "postgres"),
            ("18.0.0", "postgres"));

        var selection = ComponentResolver.SelectForAcquisition(_requirement, entry);

        Assert.NotNull(selection);
        Assert.Equal(ComponentVersion.Parse("17.5.0"), selection!.Value.Version);
    }

    [Fact]
    public void SelectForAcquisition_returns_null_when_no_version_matches()
    {
        var entry = CatalogEntry(("19.0.0", "postgres"));

        var selection = ComponentResolver.SelectForAcquisition(_requirement, entry);

        Assert.Null(selection);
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

    private sealed class FakeDetector : ISystemComponentDetector
    {
        private readonly ComponentVersion? _version;

        public FakeDetector(ComponentVersion? version)
        {
            _version = version;
        }

        public DetectedComponent? Detect(
            ComponentId id,
            DetectRule rule,
            VersionRange range,
            string? customDirectory)
        {
            if (_version is null || !range.IsSatisfiedBy(_version))
            {
                return null;
            }

            var directory = customDirectory ?? Path.Combine("/opt", "discovered");
            return new DetectedComponent(_version, directory, Path.Combine(directory, "postgres"));
        }
    }
}

public class SystemComponentDetectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-detector-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Detect_runs_the_probe_and_extracts_the_version()
    {
        var executable = Path.Combine(_root, "bin", "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.5", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var detected = detector.Detect(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "bin")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            customDirectory: null);

        Assert.NotNull(detected);
        // The probe printed "17.5"; the detector zero-pads it.
        Assert.Equal(ComponentVersion.Parse("17.5.0"), detected!.Version);
        Assert.Equal(executable, detected.ExecutablePath);
    }

    [Fact]
    public void Detect_rejects_a_version_outside_the_range()
    {
        var executable = Path.Combine(_root, "bin", "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 19.0", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var detected = detector.Detect(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "bin")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            customDirectory: null);

        Assert.Null(detected);
    }

    [Fact]
    public void Detect_rejects_a_probe_that_cannot_execute()
    {
        var executable = Path.Combine(_root, "bin", "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "stub");

        // Exit code 126: found but not executable - the typical outcome
        // of a wrong-architecture binary.
        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(126, string.Empty, "cannot execute binary file", TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var detected = detector.Detect(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "bin")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            customDirectory: null);

        Assert.Null(detected);
    }

    [Fact]
    public void Detect_prefers_the_custom_directory()
    {
        var custom = Path.Combine(_root, "custom");
        var executable = Path.Combine(custom, "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        Directory.CreateDirectory(custom);
        File.WriteAllText(executable, "stub");

        var systemExecutable = Path.Combine(_root, "system", "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        Directory.CreateDirectory(Path.GetDirectoryName(systemExecutable)!);
        File.WriteAllText(systemExecutable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 16.4.0", string.Empty, TimedOut: false));
        runner.On(systemExecutable, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.5.0", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var detected = detector.Detect(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "system")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            customDirectory: custom);

        Assert.NotNull(detected);
        Assert.Equal(executable, detected!.ExecutablePath);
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
