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

public class ComponentResolverTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-resolver-tests", Guid.NewGuid().ToString("N"));

    private readonly ComponentRequirement _requirement = new(
        ComponentId.Parse("postgresql"),
        ComponentKind.Service,
        VersionRange.Parse(">=16.4 <18"),
        Required: true,
        Description: "The project database.",
        Condition: ComponentCondition.Always,
        Detect: DetectRules(),
        HealthCheck: null);

    /// <summary>
    /// Detect rules for every operating system, so the same test data
    /// resolves on Windows, Linux and macOS runners alike.
    /// </summary>
    private static IReadOnlyDictionary<string, DetectRule> DetectRules(string pattern = "postgres \\(PostgreSQL\\) (\\d+\\.\\d+(\\.\\d+)?)")
    {
        return new Dictionary<string, DetectRule>(StringComparer.Ordinal)
        {
            ["windows"] = new DetectRule("postgres", [], ["--version"], pattern),
            ["linux"] = new DetectRule("postgres", [], ["--version"], pattern),
            ["osx"] = new DetectRule("postgres", [], ["--version"], pattern),
        };
    }

    private static CatalogEntry CatalogEntry(params (string Version, string Pattern)[] versions)
    {
        var catalogVersions = versions.Select(pair => new CatalogVersion(
            ComponentVersion.Parse(pair.Version),
            "PostgreSQL Licence",
            [CurrentPlatformArtefact()],
            new Dictionary<string, DetectRule>(StringComparer.Ordinal),
            HealthCheck: null)).ToList();

        return new CatalogEntry(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            "Database engine",
            catalogVersions);
    }

    /// <summary>
    /// An artefact for the platform the test is running on, so the same
    /// data resolves on Windows, Linux and macOS runners alike.
    /// </summary>
    private static CatalogArtefact CurrentPlatformArtefact()
    {
        return new CatalogArtefact(
            RuntimeInformation.RuntimeIdentifier,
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

        var detector = new FakeDetector(ComponentVersion.Parse("16.6.1"), _root);
        var resolver = NewResolver(store, detector);

        var resolved = resolver.Resolve(_requirement, pinned, null);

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
        var detector = new FakeDetector(null, _root);
        var pinned = new MachinePolicy(
            null, null, null, null, null, null, null, null, null, null,
            new Dictionary<string, string> { ["postgresql"] = "17.1.0" });

        var resolved = NewResolver(store, detector).Resolve(_requirement, pinned, null);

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
        var detector = new FakeDetector(ComponentVersion.Parse("16.4.2"), _root);
        var resolver = NewResolver(store, detector);

        var resolved = resolver.Resolve(_requirement, MachinePolicy.None, userPaths);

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

        var detector = new FakeDetector(ComponentVersion.Parse("16.9.0"), _root);
        var resolved = NewResolver(store, detector).Resolve(_requirement, MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(version, resolved!.Version);
        Assert.Equal(ComponentOrigin.Managed, resolved.Origin);
    }

    [Fact]
    public void System_discovery_is_used_when_store_and_user_paths_miss()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var detector = new FakeDetector(ComponentVersion.Parse("16.9.1"), _root);

        var resolved = NewResolver(store, detector).Resolve(_requirement, MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(ComponentVersion.Parse("16.9.1"), resolved!.Version);
        Assert.Equal(ComponentOrigin.External, resolved.Origin);
    }

    [Fact]
    public void Nothing_resolves_when_every_source_misses()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var resolved = NewResolver(store, new FakeDetector(null, _root))
            .Resolve(_requirement, MachinePolicy.None, null);

        Assert.Null(resolved);
    }

    [Fact]
    public void A_requirement_without_detect_rules_cannot_resolve_externally()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var requirement = _requirement with { Detect = null };

        var resolved = NewResolver(store, new FakeDetector(ComponentVersion.Parse("16.9.1"), _root))
            .Resolve(requirement, MachinePolicy.None, null);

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

        var resolved = NewResolver(store, new FakeDetector(null, _root))
            .Resolve(_requirement, MachinePolicy.None, null);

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

    [Fact]
    public void SelectArtefact_falls_back_to_a_same_os_and_architecture_artefact()
    {
        // Same OS family and architecture as the machine running the
        // test, with a different qualifier in the middle (the musl
        // case: a linux-x64 artefact serves a linux-musl-x64 machine).
        var parts = RuntimeInformation.RuntimeIdentifier.Split('-');
        var os = parts[0];
        var arch = parts[^1];
        var artefacts = new List<CatalogArtefact>
        {
            new($"{os}-qualifier-{arch}", "https://x/a", [], new string('a', 64), 10, ArchiveType.Raw, "postgres"),
        };

        var selected = ComponentResolver.SelectArtefact(artefacts);

        Assert.NotNull(selected);
    }

    [Fact]
    public void SelectArtefact_rejects_a_different_architecture()
    {
        var os = RuntimeInformation.RuntimeIdentifier.Split('-')[0];
        var artefacts = new List<CatalogArtefact>
        {
            new($"{os}-otherarch", "https://x/a", [], new string('a', 64), 10, ArchiveType.Raw, "postgres"),
        };

        var selected = ComponentResolver.SelectArtefact(artefacts);

        Assert.Null(selected);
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
        private readonly string _root;

        public FakeDetector(ComponentVersion? version, string root)
        {
            _version = version;
            _root = root;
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

            var directory = customDirectory ?? Path.Combine(_root, "discovered");
            return new DetectedComponent(_version, directory, Path.Combine(directory, "postgres"));
        }
    }
}

public class SystemComponentDetectorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-detector-tests", Guid.NewGuid().ToString("N"));

    private static string ToolName(string name)
    {
        return name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);
    }

    private static string ToolPath(string root, string name)
    {
        return Path.Combine(root, "bin", ToolName(name));
    }

    [Fact]
    public void Detect_runs_the_probe_and_extracts_the_version()
    {
        var executable = ToolPath(_root, "postgres");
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
        var executable = ToolPath(_root, "postgres");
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
        var executable = ToolPath(_root, "postgres");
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
        var customBin = Path.Combine(_root, "custom", "bin");
        var executable = Path.Combine(customBin, ToolName("postgres"));
        Directory.CreateDirectory(customBin);
        File.WriteAllText(executable, "stub");

        var systemBin = Path.Combine(_root, "system", "bin");
        var systemExecutable = Path.Combine(systemBin, ToolName("postgres"));
        Directory.CreateDirectory(systemBin);
        File.WriteAllText(systemExecutable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 16.4.0", string.Empty, TimedOut: false));
        runner.On(systemExecutable, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.5.0", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var detected = detector.Detect(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [systemBin], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            customDirectory: customBin);

        Assert.NotNull(detected);
        Assert.Equal(executable, detected!.ExecutablePath);
    }

    /// <summary>
    /// The PATH fallback: with no custom directory and no candidates, the
    /// detector probes the executable from the process PATH.
    /// </summary>
    [Fact]
    public void Detect_falls_back_to_the_process_path()
    {
        var pathDirectory = Path.Combine(_root, "on-path", "bin");
        var executable = Path.Combine(pathDirectory, ToolName("postgres"));
        Directory.CreateDirectory(pathDirectory);
        File.WriteAllText(executable, "stub");

        var original = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", pathDirectory);
        try
        {
            var runner = new FakeProcessRunner();
            runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 16.4.2", string.Empty, TimedOut: false));

            var detector = new SystemComponentDetector(runner);
            var detected = detector.Detect(
                ComponentId.Parse("postgresql"),
                new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
                VersionRange.Parse(">=16.4 <18"),
                customDirectory: null);

            Assert.NotNull(detected);
            Assert.Equal(ComponentVersion.Parse("16.4.2"), detected!.Version);
            Assert.Equal(executable, detected.ExecutablePath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", original);
        }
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
