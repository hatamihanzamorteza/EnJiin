using GameStudio.Application;
using GameStudio.Desktop.Startup;
using GameStudio.UI.Services;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The chosen-folder download step of the provisioning pipeline: every
/// folder the user pointed a consented download at receives the
/// verified archive, and the settings then record each folder as its
/// component's location, exactly like a user-chosen installation. A
/// failed download stops provisioning with the exact cause and the
/// wizard's other options.
/// </summary>
public sealed class ChosenFolderDownloadStepTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "enjiin-tests", Guid.NewGuid().ToString("N"));

    public ChosenFolderDownloadStepTests()
    {
        Directory.CreateDirectory(_root);
    }

    private StartupContext Context(AppSettings? settings = null)
    {
        var storage = new GameStudio.Platform.Storage.ResolvedStorage(
            Path.Combine(_root, "anchor"),
            Path.Combine(_root, "state"),
            Path.Combine(_root, "components"),
            Path.Combine(_root, "workspace"),
            GameStudio.Platform.Storage.StorageSource.Default,
            GameStudio.Platform.Storage.StorageSource.Default,
            GameStudio.Platform.Storage.StorageSource.Default);
        return new StartupContext
        {
            Storage = storage,
            Settings = settings ?? new AppSettings(
                Path.Combine(_root, "workspace"),
                DatabaseMode.Managed,
                AppSettings.ExternalDatabaseSecretKeyName,
                IThemeService.SystemMode,
                AppSettings.DefaultUpdateChannel,
                FirstRunCompleted: true),
        };
    }

    [Fact]
    public async Task An_empty_map_is_a_no_op_that_never_touches_the_service()
    {
        var service = new RecordingComponentService();
        var step = new ChosenFolderDownloadStep(
            new Dictionary<string, string>(),
            _ => service);

        var result = await step.RunAsync(Context());

        Assert.True(result.Succeeded);
        Assert.Empty(service.FolderDownloads);
    }

    [Fact]
    public async Task Each_folder_receives_its_download_and_becomes_the_components_location()
    {
        var service = new RecordingComponentService
        {
            FolderDownloadResult = new ComponentStatus(
                "postgresql",
                "17.5.0",
                ComponentOrigin.External,
                Path.Combine(_root, "my-postgres"),
                IsUsable: true,
                "Downloaded."),
        };
        var context = Context();
        var step = new ChosenFolderDownloadStep(
            new Dictionary<string, string> { ["postgresql"] = Path.Combine(_root, "my-postgres") },
            _ => service);

        var result = await step.RunAsync(context);

        Assert.True(result.Succeeded);
        var (id, folder) = Assert.Single(service.FolderDownloads);
        Assert.Equal("postgresql", id);
        Assert.Equal(Path.Combine(_root, "my-postgres"), folder);
        Assert.Equal(Path.Combine(_root, "my-postgres"), context.Settings!.ComponentPaths!["postgresql"]);
    }

    [Fact]
    public async Task A_failed_download_stops_the_pipeline_with_the_cause_and_the_next_options()
    {
        var service = new RecordingComponentService
        {
            FolderDownloadResult = new ComponentStatus(
                "postgresql",
                null,
                null,
                null,
                IsUsable: false,
                "'https://example.com' could not be reached."),
        };
        var step = new ChosenFolderDownloadStep(
            new Dictionary<string, string> { ["postgresql"] = Path.Combine(_root, "my-postgres") },
            _ => service);

        var result = await step.RunAsync(Context());

        Assert.False(result.Succeeded);
        Assert.Contains("could not be reached", result.FailureMessage, StringComparison.Ordinal);
        Assert.Contains("Retry, choose another folder, or import the component from a file", result.FailureMessage, StringComparison.Ordinal);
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

    private sealed class RecordingComponentService : IComponentService
    {
        public List<(string Id, string Folder)> FolderDownloads { get; } = [];

        public ComponentStatus FolderDownloadResult { get; set; } = new(
            "postgresql",
            null,
            null,
            null,
            IsUsable: false,
            "Not downloaded.");

        public Task<IReadOnlyList<ComponentStatus>> ReconcileAsync(
            DatabaseMode databaseMode,
            CancellationToken cancellationToken,
            ComponentReconcileOptions? options = null) =>
            Task.FromResult<IReadOnlyList<ComponentStatus>>([]);

        public Task<IReadOnlyList<ComponentPlan>> PlanAsync(DatabaseMode databaseMode, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ComponentPlan>>([]);

        public IReadOnlyList<ComponentStatus> ListInstalled() => [];

        public Task<bool> VerifyAsync(string id) => Task.FromResult(true);

        public void RemoveFromStore(string id, string version)
        {
        }

        public Task<ComponentStatus> ImportAsync(string id, string version, string sourcePath, string entryPoint, CancellationToken cancellationToken) =>
            Task.FromResult(new ComponentStatus(id, version, ComponentOrigin.Managed, sourcePath, true, "Imported."));

        public Task<ComponentStatus> ImportFromUrlAsync(
            string id,
            string version,
            string url,
            string sha256,
            string entryPoint,
            CancellationToken cancellationToken) =>
            Task.FromResult(new ComponentStatus(id, version, ComponentOrigin.Managed, null, true, "Imported."));

        public Task<ComponentStatus> DownloadToAsync(
            string id,
            string targetFolder,
            CancellationToken cancellationToken,
            IProgress<ComponentDownloadProgress>? progress = null)
        {
            FolderDownloads.Add((id, targetFolder));
            return Task.FromResult(FolderDownloadResult);
        }

        public Task<IReadOnlyList<ComponentScanReport>> ScanAsync(
            DatabaseMode databaseMode,
            CancellationToken cancellationToken,
            string? id = null) =>
            Task.FromResult<IReadOnlyList<ComponentScanReport>>([]);

        public Task<ComponentPathProbe> ProbePathAsync(string id, string path, CancellationToken cancellationToken) =>
            Task.FromResult(new ComponentPathProbe(false, null, $"No component found at '{path}'.", ComponentScanReport.Empty(id)));

        public string DescribeCatalog() => "baseline (sequence 1, signed: True)";

        public int CollectGarbage() => 0;
    }
}
