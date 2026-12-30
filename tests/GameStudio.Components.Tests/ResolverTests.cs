using System.Runtime.InteropServices;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Components.Scanning;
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
    /// A catalog entry whose artefacts name their runtime identifiers
    /// explicitly, for the cross-architecture selection cases.
    /// </summary>
    private static CatalogEntry RidCatalogEntry(params (string Version, string RuntimeId)[] versions)
    {
        var catalogVersions = versions.Select(pair => new CatalogVersion(
            ComponentVersion.Parse(pair.Version),
            "PostgreSQL Licence",
            [new CatalogArtefact(
                pair.RuntimeId,
                "https://downloads.example/postgres.zip",
                [],
                new string('a', 64),
                1024,
                ArchiveType.Zip,
                "bin/postgres")],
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


    /// <summary>
    /// ADR 0006: a stored install resolves with the install root and the
    /// bin directory derived from its entry point, so consumers never
    /// append "bin" again.
    /// </summary>
    [Fact]
    public void A_managed_store_install_resolves_root_and_bin_directory_from_the_entry_point()
    {
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var version = ComponentVersion.Parse("17.0.0");
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"), version, ComponentSource.Acquired, "pgsql/bin/postgres", DateTimeOffset.UtcNow));
        Directory.CreateDirectory(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version));

        var resolved = NewResolver(store, new FakeDetector(null, _root)).Resolve(_requirement, MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(
            store.GetInstallDirectory(ComponentId.Parse("postgresql"), version),
            resolved!.Root);
        Assert.Equal(
            Path.Combine(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version), "pgsql", "bin"),
            resolved.BinDirectory);
        Assert.Equal("postgres", resolved.EntryPoint);
    }

    /// <summary>
    /// ADR 0006: a discovered PostgreSQL (executable inside a directory
    /// named bin) resolves with the install root above the bin directory.
    /// </summary>
    [Fact]
    public void A_discovered_bin_directory_resolves_the_install_root_above_it()
    {
        var installRoot = Path.Combine(_root, "Program-Files", "PostgreSQL", "17");
        var detector = new FakeDetector(ComponentVersion.Parse("17.5.0"), installRoot, inBin: true);

        var resolved = NewResolver(new ManagedComponentStore(Path.Combine(_root, "components")), detector)
            .Resolve(_requirement, MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(installRoot, resolved!.Root);
        Assert.Equal(Path.Combine(installRoot, "bin"), resolved.BinDirectory);
        Assert.Equal("postgres", resolved.EntryPoint);
    }

    /// <summary>
    /// ADR 0006: a flat discovery (the executable directly in the
    /// directory, the PATH layout) makes the directory its own root.
    /// </summary>
    [Fact]
    public void A_discovered_flat_directory_is_its_own_root()
    {
        var flat = Path.Combine(_root, "flat-bin");
        var detector = new FakeDetector(ComponentVersion.Parse("16.4.0"), flat, inBin: false);

        var resolved = NewResolver(new ManagedComponentStore(Path.Combine(_root, "components")), detector)
            .Resolve(_requirement, MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Equal(flat, resolved!.Root);
        Assert.Equal(flat, resolved.BinDirectory);
    }

    /// <summary>
    /// F2: when the user-chosen directory holds nothing, the resolution
    /// report names the directory and what was probed in it.
    /// </summary>
    [Fact]
    public void A_user_chosen_directory_without_the_component_reports_exactly_what_was_probed()
    {
        var chosen = Path.Combine(_root, "chosen");
        Directory.CreateDirectory(chosen);
        var store = new ManagedComponentStore(Path.Combine(_root, "components"));
        var detector = new FakeDetector(null, chosen);

        var resolution = NewResolver(store, detector)
            .ResolveDetailed(_requirement, MachinePolicy.None, new Dictionary<string, string> { ["postgresql"] = chosen });

        Assert.Null(resolution.Component);
        Assert.NotNull(resolution.Report);
        Assert.Contains(chosen, resolution.Report, StringComparison.Ordinal);
        Assert.Contains("postgres", resolution.Report, StringComparison.Ordinal);
    }

    /// <summary>
    /// F3: discovery explains why a candidate was chosen when several
    /// installations match.
    /// </summary>
    [Fact]
    public void A_discovery_among_several_installations_records_the_choice()
    {
        var installRoot = Path.Combine(_root, "multi");
        var detector = new FakeDetector(ComponentVersion.Parse("17.5.0"), installRoot, inBin: true);

        var resolved = NewResolver(new ManagedComponentStore(Path.Combine(_root, "components")), detector)
            .Resolve(_requirement, MachinePolicy.None, null);

        Assert.NotNull(resolved);
        Assert.Contains("version 17.5.0", resolved!.Note, StringComparison.Ordinal);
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

    [Fact]
    public void SelectArtefact_serves_an_x64_artefact_to_an_arm64_Mac_under_Rosetta()
    {
        // The only macOS PostgreSQL binaries anyone publishes are x64;
        // macOS runs them through Rosetta 2, so the arm64 Mac still gets
        // the managed download instead of falling back to discovery.
        var artefacts = new List<CatalogArtefact>
        {
            new("osx-x64", "https://x/a", [], new string('a', 64), 10, ArchiveType.Raw, "postgres"),
        };

        var selected = ComponentResolver.SelectArtefact(artefacts, runtimeIdentifier: "osx-arm64");

        Assert.NotNull(selected);
        Assert.Equal("osx-x64", selected!.RuntimeId);
    }

    [Fact]
    public void SelectArtefact_prefers_the_native_arm64_artefact_over_the_Rosetta_fallback()
    {
        var artefacts = new List<CatalogArtefact>
        {
            new("osx-x64", "https://x/a", [], new string('a', 64), 10, ArchiveType.Raw, "postgres"),
            new("osx-arm64", "https://x/b", [], new string('b', 64), 10, ArchiveType.Raw, "postgres"),
        };

        var selected = ComponentResolver.SelectArtefact(artefacts, runtimeIdentifier: "osx-arm64");

        Assert.NotNull(selected);
        Assert.Equal("osx-arm64", selected!.RuntimeId);
    }

    [Fact]
    public void SelectArtefact_never_falls_across_architectures_on_Linux()
    {
        // x64 Linux binaries do not run on arm64 Linux; an arm64 Linux
        // machine falls back to discovery and offline import instead.
        var artefacts = new List<CatalogArtefact>
        {
            new("linux-x64", "https://x/a", [], new string('a', 64), 10, ArchiveType.Raw, "postgres"),
        };

        var selected = ComponentResolver.SelectArtefact(artefacts, runtimeIdentifier: "linux-arm64");

        Assert.Null(selected);
    }

    [Fact]
    public void SelectArtefact_lets_a_windows_arm64_machine_run_the_x64_build_under_emulation()
    {
        // Windows ARM64 runs x64 binaries through the OS's built-in
        // emulation (ADR 0021): the artefact is offered and the wizard
        // notes the translation, the same way Rosetta is noted on macOS.
        var artefacts = new List<CatalogArtefact>
        {
            new("win-x64", "https://x/a", [], new string('a', 64), 10, ArchiveType.Raw, "postgres"),
        };

        var selected = ComponentResolver.SelectArtefact(artefacts, runtimeIdentifier: "win-arm64");

        Assert.NotNull(selected);
        Assert.Equal("win-x64", selected!.RuntimeId);
        Assert.True(ComponentResolver.RunsTranslated("win-arm64", "win-x64"));
        Assert.False(ComponentResolver.RunsUnderRosetta("win-arm64", "win-x64"));
    }

    [Fact]
    public void SelectForAcquisition_downloads_the_x64_build_for_an_arm64_Mac()
    {
        var entry = RidCatalogEntry(
            ("17.5.0", "osx-x64"));

        var selection = ComponentResolver.SelectForAcquisition(
            _requirement, entry, runtimeIdentifier: "osx-arm64");

        Assert.NotNull(selection);
        Assert.Equal("osx-x64", selection!.Value.Artefact.RuntimeId);
    }

    [Fact]
    public void RunsUnderRosetta_names_exactly_the_apple_silicon_case()
    {
        Assert.True(ComponentResolver.RunsUnderRosetta("osx-arm64", "osx-x64"));
        Assert.False(ComponentResolver.RunsUnderRosetta("osx-arm64", "osx-arm64"));
        Assert.False(ComponentResolver.RunsUnderRosetta("osx-x64", "osx-x64"));
        Assert.False(ComponentResolver.RunsUnderRosetta("linux-musl-x64", "linux-x64"));
        Assert.False(ComponentResolver.RunsUnderRosetta("win-arm64", "win-x64"));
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
        private readonly bool _inBin;

        public FakeDetector(ComponentVersion? version, string root, bool inBin = false)
        {
            _version = version;
            _root = root;
            _inBin = inBin;
        }

        public ScanReport Scan(
            ComponentId id,
            DetectRule rule,
            VersionRange range,
            string? customDirectory,
            int? requiredMajor = null,
            IReadOnlyList<string>? rememberedDirectories = null)
        {
            var directory = customDirectory ?? _root;
            var probes = new List<ScanProbe>
            {
                new("folder", Path.Combine(directory, "bin", "postgres"), _version is null ? "did not run" : $"version {_version}"),
            };

            if (_version is null || !range.IsSatisfiedBy(_version))
            {
                return new ScanReport(id.Value, probes, []);
            }

            var binDirectory = _inBin ? Path.Combine(directory, "bin") : directory;
            var executable = Path.Combine(binDirectory, "postgres");
            var fit = range.IsSatisfiedBy(_version) ? InstallationFit.Usable : InstallationFit.TooOld;
            return new ScanReport(
                id.Value,
                probes,
                [new ScannedInstallation(executable, _version, fit, $"version {_version} is inside the required range {range}", SourceKind: "folder")]);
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
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "bin")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            null);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

        Assert.NotNull(detected);
        // The probe printed "17.5"; the detector zero-pads it.
        Assert.Equal(ComponentVersion.Parse("17.5.0"), detected!.Version);
        Assert.Equal(executable, detected.ExecutablePath);
        Assert.Contains(report.Installations, installation => installation.Fit == InstallationFit.Usable);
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
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "bin")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            null);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

        Assert.Null(detected);
        Assert.Contains(report.Installations, installation => installation.Fit == InstallationFit.TooNew);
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
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [Path.Combine(_root, "bin")], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            null);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

        Assert.Null(detected);
        Assert.Contains(report.Installations, installation => installation.Fit == InstallationFit.NotRunnable);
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
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [systemBin], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            customBin);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, customBin);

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
            var report = detector.Scan(
                ComponentId.Parse("postgresql"),
                new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
                VersionRange.Parse(">=16.4 <18"),
                null);
            var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

            Assert.NotNull(detected);
            Assert.Equal(ComponentVersion.Parse("16.4.2"), detected!.Version);
            Assert.Equal(executable, detected.ExecutablePath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", original);
        }
    }

    /// <summary>
    /// F2: the user-chosen directory may be the install root (the
    /// executable lives in its bin subdirectory), which is what the
    /// recovery window's example shows.
    /// </summary>
    [Fact]
    public void Detect_accepts_a_custom_directory_that_is_the_install_root()
    {
        var installRoot = Path.Combine(_root, "chosen-root");
        var executable = Path.Combine(installRoot, "bin", ToolName("postgres"));
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.5", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            installRoot);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, installRoot);

        Assert.NotNull(detected);
        Assert.Equal(executable, detected!.ExecutablePath);
        Assert.Equal(Path.GetDirectoryName(executable), detected.BinDirectory);
    }

    /// <summary>
    /// F3: every candidate is probed and the highest version inside the
    /// range wins, not the first that happens to respond.
    /// </summary>
    [Fact]
    public void Detect_picks_the_highest_version_across_candidates()
    {
        var older = Path.Combine(_root, "v16", "bin");
        var newer = Path.Combine(_root, "v17", "bin");
        foreach (var directory in new[] { older, newer })
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, ToolName("postgres")), "stub");
        }

        var runner = new FakeProcessRunner();
        runner.On(Path.Combine(older, ToolName("postgres")), _ => new ProcessResult(0, "postgres (PostgreSQL) 16.6", string.Empty, TimedOut: false));
        runner.On(Path.Combine(newer, ToolName("postgres")), _ => new ProcessResult(0, "postgres (PostgreSQL) 17.2", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner);
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [older, newer], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            null);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

        Assert.NotNull(detected);
        Assert.Equal(ComponentVersion.Parse("17.2.0"), detected!.Version);
        Assert.Contains("highest", detected.Note, StringComparison.Ordinal);
        Assert.Contains("16.6.0", detected.Note, StringComparison.Ordinal);
    }

    /// <summary>
    /// F3: candidates expand environment variables in all three spellings
    /// the expander understands.
    /// </summary>
    [Fact]
    public void Detect_expands_environment_variables_in_candidates()
    {
        var bin = Path.Combine(_root, "env", "bin");
        Directory.CreateDirectory(bin);
        var executable = Path.Combine(bin, ToolName("postgres"));
        File.WriteAllText(executable, "stub");

        var original = Environment.GetEnvironmentVariable("ENJIIN_TEST_PG_ROOT");
        Environment.SetEnvironmentVariable("ENJIIN_TEST_PG_ROOT", Path.Combine(_root, "env"));
        try
        {
            var runner = new FakeProcessRunner();
            runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.0", string.Empty, TimedOut: false));

            var detector = new SystemComponentDetector(runner, new PathCandidateExpander());
            var windowsSpelling = OperatingSystem.IsWindows() ? "%ENJIIN_TEST_PG_ROOT%\\bin" : "${ENJIIN_TEST_PG_ROOT}/bin";
            var report = detector.Scan(
                ComponentId.Parse("postgresql"),
                new DetectRule("postgres", [windowsSpelling], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
                VersionRange.Parse(">=16.4"),
                null);
            var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

            Assert.NotNull(detected);
            Assert.Equal(executable, detected!.ExecutablePath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("ENJIIN_TEST_PG_ROOT", original);
        }
    }

    /// <summary>
    /// F3: version-folder wildcards match every installed major version,
    /// so the manifest needs one candidate for all of them.
    /// </summary>
    [Fact]
    public void Detect_globs_version_folders_in_candidates()
    {
        var root = Path.Combine(_root, "postgres-versions");
        foreach (var major in new[] { "16", "17" })
        {
            var bin = Path.Combine(root, major, "bin");
            Directory.CreateDirectory(bin);
            File.WriteAllText(Path.Combine(bin, ToolName("postgres")), "stub");
        }

        var runner = new FakeProcessRunner();
        runner.On(Path.Combine(root, "16", "bin", ToolName("postgres")), _ => new ProcessResult(0, "postgres (PostgreSQL) 16.4", string.Empty, TimedOut: false));
        runner.On(Path.Combine(root, "17", "bin", ToolName("postgres")), _ => new ProcessResult(0, "postgres (PostgreSQL) 17.5", string.Empty, TimedOut: false));

        var detector = new SystemComponentDetector(runner, new PathCandidateExpander());
        var pattern = Path.Combine(root, "*") + Path.DirectorySeparatorChar + "bin";
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [pattern], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4 <18"),
            null);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

        Assert.NotNull(detected);
        Assert.Equal(ComponentVersion.Parse("17.5.0"), detected!.Version);
    }

    /// <summary>
    /// F3: <c>registry:</c> candidates go through the injected registry
    /// lookup, so Windows installer records are found without a literal
    /// path.
    /// </summary>
    [Fact]
    public void Detect_uses_registry_candidates_through_the_expander()
    {
        var installRoot = Path.Combine(_root, "registry-root");
        var bin = Path.Combine(installRoot, "bin");
        Directory.CreateDirectory(bin);
        var executable = Path.Combine(bin, ToolName("postgres"));
        File.WriteAllText(executable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 17.4", string.Empty, TimedOut: false));

        var expander = new PathCandidateExpander(new FakeRegistryLookup(
            new RegistryInstallation(installRoot, "17.4", @"HKLM\SOFTWARE\PostgreSQL\Installations\postgresql-x64-17")));
        var detector = new SystemComponentDetector(runner, expander);
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", ["registry:postgresql"], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            null);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, null);

        Assert.NotNull(detected);
        Assert.Equal(executable, detected!.ExecutablePath);
    }

    /// <summary>
    /// F2: when nothing is found, the probe log tells the caller exactly
    /// which paths were tried, for the not-found message.
    /// </summary>
    [Fact]
    public void Detect_reports_every_probed_path_when_nothing_is_found()
    {
        var chosen = Path.Combine(_root, "empty-choice");
        Directory.CreateDirectory(chosen);
        var runner = new FakeProcessRunner();

        var detector = new SystemComponentDetector(runner);
        var report = detector.Scan(
            ComponentId.Parse("postgresql"),
            new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            VersionRange.Parse(">=16.4"),
            chosen);
        var detected = SystemComponentDetector.Select(ComponentId.Parse("postgresql"), report, chosen);

        Assert.Null(detected);
        // The report names what was looked for, even when nothing was
        // found: the "Where I looked" list can never be empty here.
        Assert.Contains(
            report.Probes,
            probe => probe.Result == "no executable" && probe.Detail?.Contains("postgres", StringComparison.Ordinal) == true);
        Assert.Contains(report.Probes, probe => probe.Result == "no executable" && probe.Location == chosen);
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
/// A registry lookup that answers from a script, so registry-based
/// discovery is testable on every OS.
/// </summary>
internal sealed class FakeRegistryLookup(params RegistryInstallation[] installations)
    : GameStudio.Components.Resolution.IRegistryLookup
{
    private readonly IReadOnlyList<RegistryInstallation> _installations = installations;

    public IReadOnlyList<RegistryInstallation> FindInstallations(string componentKey)
        => _installations.Where(record => record.Source.Contains(componentKey, StringComparison.OrdinalIgnoreCase)).ToList();
}
