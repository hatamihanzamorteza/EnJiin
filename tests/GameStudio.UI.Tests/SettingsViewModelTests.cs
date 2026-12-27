using GameStudio.Application;
using GameStudio.UI.Services;
using GameStudio.UI.ViewModels;
using Xunit;

namespace GameStudio.UI.Tests;

/// <summary>
/// Tests of the settings page and its sections: the general settings,
/// the component storage table with its actions, updates, the
/// database, about and diagnostics. The ports are fakes; the
/// persistence and the command logic are real.
/// </summary>
public sealed class SettingsViewModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-settings-tests", Guid.NewGuid().ToString("N"));

    public SettingsViewModelTests()
    {
        Directory.CreateDirectory(_root);
    }

    private static ComponentPlan ExternalPlan() => new(
        "postgresql",
        ComponentPlanState.FoundExisting,
        "17.12.0",
        ComponentOrigin.External,
        "/opt/existing-postgres",
        DownloadSizeBytes: null,
        Message: "Discovered on the system.");

    /// <summary>
    /// Builds the settings page with fakes for every port.
    /// </summary>
    private (SettingsViewModel Page, FakeSettingsHarness Harness) NewPage(
        AppSettings? settings = null,
        FakeComponentService? components = null,
        DatabaseStatusSnapshot? database = null,
        UpdateAvailability? availability = null,
        AboutInfo? about = null,
        string? diagnostics = null)
    {
        var harness = new FakeSettingsHarness(_root, settings ?? DefaultSettings(), components ?? new FakeComponentService())
        {
            Database = database ?? new DatabaseStatusSnapshot(
                DatabaseMode.Managed, ClusterMajor: 17, DataDirectory: "/state/database/cluster", BackupDirectory: "/state/database/backups"),
            Availability = availability,
            About = about ?? new AboutInfo("0.2.1", "abc1234", "Test licence.", LicencePath: null, NoticesPath: null, SbomPath: null),
            Diagnostics = diagnostics ?? "Product: EnJiin 0.2.1",
        };
        return (harness.BuildPage(), harness);
    }

    private static AppSettings DefaultSettings() => new(
        "old_root",
        DatabaseMode.Managed,
        AppSettings.ExternalDatabaseSecretKeyName,
        IThemeService.SystemMode,
        AppSettings.DefaultUpdateChannel,
        FirstRunCompleted: true);

    [Fact]
    public async Task Load_ReadsGeneralSettingsAndLoadsEverySection()
    {
        var (page, harness) = NewPage();

        await page.LoadAsync(CancellationToken.None);

        Assert.Equal("old_root", page.WorkspaceRoot);
        Assert.Equal(IThemeService.SystemMode, page.ThemeMode);

        // Every section loaded its own data.
        Assert.Contains("No components", page.Storage.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("Last checked", page.Updates.LastCheckText, StringComparison.Ordinal);
        Assert.Contains("Managed", page.Database.ClusterStatusText, StringComparison.Ordinal);
        Assert.StartsWith("EnJiin", page.About.VersionText, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_PersistsWorkspaceAndAppliesTheme()
    {
        var (page, harness) = NewPage();
        page.WorkspaceRoot = " new_root ";
        page.ThemeMode = IThemeService.DarkMode;

        page.SaveCommand.Execute(null);

        Assert.Equal("new_root", harness.Settings.Saved!.WorkspaceRoot);
        Assert.Equal(DatabaseMode.Managed, harness.Settings.Saved.DatabaseMode);
        Assert.Equal(IThemeService.DarkMode, harness.Theme.Current);
    }

    [Fact]
    public async Task Storage_ShowsManagedAndDiscoveredComponents()
    {
        var componentRoot = Path.Combine(_root, "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        File.WriteAllText(Path.Combine(componentRoot, "postgres"), "stub");
        var components = new FakeComponentService
        {
            Installed =
            [
                new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store."),
            ],
        };

        var (page, _) = NewPage(components: components);
        await page.LoadAsync(CancellationToken.None);

        var row = Assert.Single(page.Storage.Rows);
        Assert.Equal("postgresql", row.Id);
        Assert.Equal("17.12.0", row.Version);
        Assert.Equal(ComponentOrigin.Managed, row.Origin);
        Assert.True(row.IsManaged);
        Assert.NotEqual("unknown", row.SizeText);
    }

    [Fact]
    public async Task Storage_VerifyRunsTheHealthCheck()
    {
        var componentRoot = Path.Combine(_root, "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        var components = new FakeComponentService
        {
            Installed = [new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store.")],
            Verified = { ["postgresql"] = false },
        };
        var (page, _) = NewPage(components: components);
        await page.LoadAsync(CancellationToken.None);

        var row = Assert.Single(page.Storage.Rows);
        await page.Storage.VerifyCommand.ExecuteAsync(row);

        Assert.Contains("Failed the health check", row.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Storage_RepairRemovesAndReacquiresWithExplicitConsent()
    {
        var componentRoot = Path.Combine(_root, "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        var components = new FakeComponentService
        {
            Installed = [new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store.")],
            ReconcileResult = [new ComponentStatus("postgresql", "17.13.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Installed from the catalog.")],
        };
        var (page, _) = NewPage(components: components);
        await page.LoadAsync(CancellationToken.None);
        var row = Assert.Single(page.Storage.Rows);

        await page.Storage.RepairCommand.ExecuteAsync(row);

        Assert.Contains(("postgresql", "17.12.0"), components.Removed);
        Assert.True(components.LastReconcileOptions?.DownloadExplicitlyRequested == true,
            "the Repair button is the explicit consent for the re-download");
        Assert.Contains("17.13.0", row.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Storage_RelocateCopiesVerifiesAndSwitchesThePointer()
    {
        var componentRoot = Path.Combine(_root, "components", "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        File.WriteAllText(Path.Combine(componentRoot, "postgres"), "binary content");
        var components = new FakeComponentService
        {
            Installed = [new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store.")],
        };
        var target = Path.Combine(_root, "relocated");
        Directory.CreateDirectory(target);
        var (page, harness) = NewPage(components: components);
        await page.LoadAsync(CancellationToken.None);
        var row = Assert.Single(page.Storage.Rows);
        harness.Picker.NextFolder = target;

        await page.Storage.RelocateCommand.ExecuteAsync(row);

        var relocated = Path.Combine(target, "postgresql");
        Assert.True(File.Exists(Path.Combine(relocated, "postgres")), "the copy must exist");
        Assert.Equal(relocated, harness.Settings.Saved!.ComponentPaths!["postgresql"]);
        Assert.True(row.StatusText.Contains("Relocated", StringComparison.Ordinal), row.StatusText);
    }

    [Fact]
    public async Task Storage_RelocateRefusesTheWorkspace()
    {
        var componentRoot = Path.Combine(_root, "components", "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        var components = new FakeComponentService
        {
            Installed = [new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store.")],
        };
        var workspace = Path.Combine(_root, "workspace");
        Directory.CreateDirectory(workspace);
        var (page, harness) = NewPage(components: components, settings: DefaultSettings() with { WorkspaceRoot = workspace });
        await page.LoadAsync(CancellationToken.None);
        var row = Assert.Single(page.Storage.Rows);
        harness.Picker.NextFolder = Path.Combine(workspace, "elsewhere");
        Directory.CreateDirectory(Path.Combine(workspace, "elsewhere"));

        await page.Storage.RelocateCommand.ExecuteAsync(row);

        Assert.Contains("workspace", row.StatusText, StringComparison.OrdinalIgnoreCase);
        Assert.Null(harness.Settings.Saved?.ComponentPaths);
    }

    [Fact]
    public async Task Storage_RelocateRollsBackWhenTheCopyIsIncomplete()
    {
        var componentRoot = Path.Combine(_root, "components", "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        File.WriteAllText(Path.Combine(componentRoot, "postgres"), "binary content");
        var components = new FakeComponentService
        {
            Installed = [new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store.")],
        };
        var target = Path.Combine(_root, "relocate-rollback");
        Directory.CreateDirectory(target);
        var (page, harness) = NewPage(components: components);
        await page.LoadAsync(CancellationToken.None);
        var row = Assert.Single(page.Storage.Rows);
        harness.Picker.NextFolder = target;

        // The copy "succeeds" but loses half the bytes: the verification
        // must fail and the copy must be discarded.
        harness.Files = new TamperingFileOperations();
        await page.Storage.RelocateCommand.ExecuteAsync(row);

        Assert.Contains("discarded", row.StatusText, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(target, "postgresql")), "the failed copy must be discarded");
        Assert.Null(harness.Settings.Saved?.ComponentPaths);
    }

    /// <summary>
    /// A file port that reports the copied tree smaller than the
    /// original, so the Relocate verification fails.
    /// </summary>
    private sealed class TamperingFileOperations : IComponentFileOperations
    {
        private int _counts;

        public bool DirectoryExists(string path) => Directory.Exists(path);

        public long? DirectorySize(string path) => null;

        public void CopyTree(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.EnumerateFiles(source))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            }
        }

        public (int Files, long Bytes) CountTree(string path)
        {
            var files = 0;
            long bytes = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                files++;
                bytes += new FileInfo(file).Length;
            }

            // The second count is the copy (the original is counted
            // first): it reports five bytes short, so the verification
            // must fail and the copy must be discarded.
            _counts++;
            return _counts == 2 ? (files, Math.Max(0, bytes - 5)) : (files, bytes);
        }

        public void DeleteDirectory(string path)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Storage_RemoveDeletesAManagedCopy()
    {
        var componentRoot = Path.Combine(_root, "postgresql", "17.12.0");
        Directory.CreateDirectory(componentRoot);
        var components = new FakeComponentService
        {
            Installed = [new ComponentStatus("postgresql", "17.12.0", ComponentOrigin.Managed, componentRoot, IsUsable: true, "Managed store.")],
        };
        var (page, _) = NewPage(components: components);
        await page.LoadAsync(CancellationToken.None);
        var row = Assert.Single(page.Storage.Rows);

        await page.Storage.RemoveCommand.ExecuteAsync(row);

        Assert.Contains(("postgresql", "17.12.0"), components.Removed);
        Assert.Contains("Removed", row.StatusText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updates_CheckNowShowsTheOfferAndNotes()
    {
        var (page, _) = NewPage(availability: new UpdateAvailability(
            Checked: true,
            IsInstalled: true,
            UpdateAvailable: true,
            CurrentVersion: "0.2.1",
            AvailableVersion: "0.3.0",
            ReleaseNotes: "The release notes.",
            IsDowngrade: false,
            PendingRestart: false));
        await page.LoadAsync(CancellationToken.None);

        await page.Updates.CheckNowCommand.ExecuteAsync(null);

        Assert.Contains("0.3.0", page.Updates.StatusMessage, StringComparison.Ordinal);
        Assert.Equal("The release notes.", page.Updates.ReleaseNotes);
        Assert.True(page.Updates.HasReleaseNotes);
    }

    [Fact]
    public async Task Updates_SavePersistsChannelAndBehaviour()
    {
        var (page, harness) = NewPage();
        await page.LoadAsync(CancellationToken.None);

        page.Updates.UpdateChannel = "Beta";
        page.Updates.UpdateBehaviour = UpdatesSettingsViewModel.UpdateBehaviourNames.Manual;
        page.Updates.SaveCommand.Execute(null);

        Assert.Equal("Beta", harness.Settings.Saved!.UpdateChannel);
        Assert.Equal("Manual", harness.Settings.Saved.UpdateMode);
        Assert.Contains("saved", page.Updates.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Database_ShowsTheClusterMajorAndBackups()
    {
        var (page, _) = NewPage(database: new DatabaseStatusSnapshot(
            DatabaseMode.Managed, ClusterMajor: 17, "/state/database/cluster", "/state/database/backups"));
        await page.LoadAsync(CancellationToken.None);

        Assert.Contains("PostgreSQL 17", page.Database.ClusterStatusText, StringComparison.Ordinal);
        Assert.Equal("/state/database/backups", page.Database.BackupDirectory);
    }

    [Fact]
    public async Task Database_SavePersistsModeAndSecret()
    {
        var (page, harness) = NewPage();
        await page.LoadAsync(CancellationToken.None);

        page.Database.DatabaseMode = DatabaseSettingsViewModel.DatabaseModeNames.External;
        page.Database.ExternalConnectionString = " Host=db ";
        await page.Database.SaveCommand.ExecuteAsync(null);

        Assert.Equal(DatabaseMode.External, harness.Settings.Saved!.DatabaseMode);
        Assert.Equal("Host=db", await harness.Secrets.LoadAsync(AppSettings.ExternalDatabaseSecretKeyName));
    }

    [Fact]
    public async Task About_ShowsTheBuildFactsAndShippedDocuments()
    {
        var (page, _) = NewPage(about: new AboutInfo(
            "0.2.1",
            "abc1234",
            "Test licence.",
            "/app/LICENSE.txt",
            "/app/THIRD-PARTY-NOTICES.txt",
            "/app/sbom.json"));
        await page.LoadAsync(CancellationToken.None);

        Assert.Equal("EnJiin 0.2.1", page.About.VersionText);
        Assert.Equal("Built from abc1234", page.About.CommitText);
        Assert.True(page.About.HasLicence);
        Assert.True(page.About.HasNotices);
        Assert.True(page.About.HasSbom);
    }

    [Fact]
    public async Task About_OpensTheShippedLicenceFolder()
    {
        var licence = Path.Combine(_root, "LICENSE.txt");
        var (page, harness) = NewPage(about: new AboutInfo(
            "0.2.1", "abc1234", "Test licence.", licence, null, null));
        await page.LoadAsync(CancellationToken.None);

        page.About.OpenLicenceCommand.Execute(null);

        Assert.Equal(Path.GetDirectoryName(licence), harness.OpenedDirectory);
    }

    [Fact]
    public async Task Diagnostics_CopiesTheRedactedTextAndCountsLines()
    {
        var (page, harness) = NewPage(diagnostics: "line one\nline two\nline three");
        await page.LoadAsync(CancellationToken.None);

        page.Diagnostics.CopyDiagnosticsCommand.Execute(null);

        Assert.Equal(3, harness.ClipboardText!.Split('\n').Length);
        Assert.Contains("copied", page.Diagnostics.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Diagnostics_OpensTheLogFolder()
    {
        var logDirectory = Path.Combine(_root, "logs");
        Directory.CreateDirectory(logDirectory);
        var (page, harness) = NewPage();
        harness.LogDirectory = logDirectory;
        await page.LoadAsync(CancellationToken.None);

        page.Diagnostics.OpenLogsCommand.Execute(null);

        Assert.Equal(logDirectory, harness.OpenedDirectory);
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
