using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The real-discovery proof on a real Windows machine: GitHub's
/// Windows runner image ships a PostgreSQL under Program Files, and the
/// machine scan must find it, learn its version from the executable
/// itself, and classify it against what this build needs - too old when
/// its major is below the required one, usable when it is inside the
/// range. The runner is not Windows 11 and nothing here depends on the
/// OS version: the scan only reads folders, environment variables, the
/// registry and the PATH, exactly as it would on any Windows 10, 11 or
/// Server machine.
/// </summary>
public sealed class WindowsRealDiscoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    public WindowsRealDiscoveryTests()
    {
        Directory.CreateDirectory(_root);
    }

    /// <summary>
    /// Skips this proof on non-Windows machines, naming the reason -
    /// the Windows probes need a Windows runner.
    /// </summary>
    private static void SkipUnlessWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The real Windows machine probes need a Windows runner; the ci workflow runs this suite there.");
        }
    }

    [Fact]
    public async Task The_runner_postgresql_is_found_learned_and_classified()
    {
        SkipUnlessWindows();

        var programFilesPostgres = FindProgramFilesPostgreSQL();
        if (programFilesPostgres is null)
        {
            // The proof needs a machine that actually has a PostgreSQL
            // installation; the CI Windows runner does.
            Assert.Fail(
                "No PostgreSQL installation under Program Files: this proof needs the runner image that ships one.");
            return;
        }

        var service = ComponentServiceBuilder.Build(
            Path.Combine(_root, "components"),
            GameStudio.UI.Services.AppSettings.Default,
            MachinePolicy.Load() with { ComponentPaths = null, PinnedComponents = null },
            Path.Combine(_root, "state"));

        var reports = await service.ScanAsync(DatabaseMode.Managed, CancellationToken.None);
        var postgres = Assert.Single(reports, report => report.Id == "postgresql");

        // The scan must have searched: registry, folders, environment
        // variables and the PATH all appear in the report.
        Assert.NotEmpty(postgres.Probes);
        Assert.Contains(postgres.Probes, probe =>
            probe.Location.Contains("PostgreSQL", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(postgres.Probes, probe => probe.Kind == "path");

        // The installation the runner ships was found, and the scan
        // learned its version by running the executable.
        var installed = Assert.Single(postgres.Installations, installation =>
            installation.ExecutablePath.StartsWith(
                programFilesPostgres,
                StringComparison.OrdinalIgnoreCase));
        Assert.False(string.IsNullOrWhiteSpace(installed.Version));

        // The classification follows the requirement's range, whatever
        // version the runner ships: inside the range is usable, below it
        // is too old - never a silent maybe.
        var major = int.Parse(installed.Version!.Split('.')[0], System.Globalization.CultureInfo.InvariantCulture);
        var required = LoadManifestRange();
        var expectedUsable = required.IsSatisfiedBy(
            GameStudio.Components.Model.ComponentVersion.Parse(installed.Version));
        Assert.Equal(expectedUsable, installed.Fit == ComponentScanFit.Usable);
        if (!expectedUsable)
        {
            Assert.Equal(ComponentScanFit.TooOld, installed.Fit);
            Assert.Contains("old", installed.Detail, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task A_folder_the_user_points_at_is_probed_the_same_way()
    {
        SkipUnlessWindows();

        // The same scanner serves the wizard's typed-path validation:
        // pointing at an empty folder must say what was looked for
        // there, pointing at the runner's own installation must find it
        // and state the version.
        var service = ComponentServiceBuilder.Build(
            Path.Combine(_root, "components"),
            GameStudio.UI.Services.AppSettings.Default,
            MachinePolicy.Load() with { ComponentPaths = null, PinnedComponents = null },
            Path.Combine(_root, "state"));

        var empty = Directory.CreateDirectory(Path.Combine(_root, "nowhere"));
        var probe = await service.ProbePathAsync("postgresql", empty.FullName, CancellationToken.None);
        Assert.False(probe.Usable);
        Assert.NotEmpty(probe.Message);

        var programFilesPostgres = FindProgramFilesPostgreSQL();
        if (programFilesPostgres is null)
        {
            return;
        }

        var found = await service.ProbePathAsync("postgresql", programFilesPostgres, CancellationToken.None);
        Assert.True(found.Usable);
        Assert.False(string.IsNullOrWhiteSpace(found.Version));
    }

    private static string? FindProgramFilesPostgreSQL()
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var root = Path.Combine(programFiles, "PostgreSQL");
        if (!Directory.Exists(root))
        {
            return null;
        }

        return Directory.GetDirectories(root)
            .Select(dir => Path.Combine(dir, "bin"))
            .FirstOrDefault(Directory.Exists);
    }

    private static GameStudio.Components.Model.VersionRange LoadManifestRange()
    {
        var assembly = typeof(ReconcileComponentsStep).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith("components.manifest.json", StringComparison.Ordinal));
        Assert.NotNull(resourceName);
        using var stream = assembly.GetManifestResourceStream(resourceName!)!;
        using var reader = new StreamReader(stream);
        var manifest = GameStudio.Components.Manifest.RequirementsManifest.Parse(reader.ReadToEnd());
        var requirement = manifest.Find(GameStudio.Components.Model.ComponentId.Parse("postgresql"));
        Assert.NotNull(requirement);
        return requirement!.Range;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
            // The test never created it.
        }
    }
}
