using GameStudio.Application;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Downloads the components the user pointed at their own folder into
/// exactly that folder, before reconciliation runs: the archive is
/// fetched from the same verified list a store download uses, its
/// SHA-256 is checked, it is unpacked there and health-checked. The
/// folder is then recorded as the component's location in the settings,
/// so the reconcile step that follows finds it the same way it finds
/// any user-chosen installation. A download that fails stops
/// provisioning with the exact cause and the wizard's other options.
/// </summary>
public sealed class ChosenFolderDownloadStep : IStartupStep
{
    private readonly IReadOnlyDictionary<string, string> _downloadFolders;
    private readonly Func<StartupContext, IComponentService> _serviceFactory;

    /// <summary>Gets the step display name.</summary>
    public string Name => "Downloading components into the chosen folders";

    /// <summary>
    /// Initializes the step with the folders the user chose.
    /// </summary>
    /// <param name="downloadFolders">Component ids and the folders their consented downloads unpack into.</param>
    public ChosenFolderDownloadStep(IReadOnlyDictionary<string, string> downloadFolders)
        : this(downloadFolders, BuildService)
    {
    }

    /// <summary>
    /// Initializes the step with a custom service factory, for tests.
    /// </summary>
    /// <param name="downloadFolders">Component ids and the folders their consented downloads unpack into.</param>
    /// <param name="serviceFactory">Builds the component service for a startup context.</param>
    public ChosenFolderDownloadStep(
        IReadOnlyDictionary<string, string> downloadFolders,
        Func<StartupContext, IComponentService> serviceFactory)
    {
        _downloadFolders = downloadFolders ?? throw new ArgumentNullException(nameof(downloadFolders));
        _serviceFactory = serviceFactory ?? throw new ArgumentNullException(nameof(serviceFactory));
    }

    /// <inheritdoc />
    public async Task<StartupStepResult> RunAsync(StartupContext context)
    {
        if (context.Settings is null || context.Storage is null)
        {
            return StartupStepResult.Failure("Storage and settings must load before components can be downloaded.");
        }

        if (_downloadFolders.Count == 0)
        {
            return StartupStepResult.Success;
        }

        var service = _serviceFactory(context);
        var paths = new Dictionary<string, string>(context.Settings.ComponentPaths ?? NoPaths, StringComparer.Ordinal);

        foreach (var (id, folder) in _downloadFolders)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                continue;
            }

            var status = await service.DownloadToAsync(
                id,
                folder.Trim(),
                context.CancellationToken,
                new Progress<ComponentDownloadProgress>(progress =>
                    context.Log(
                        "INFO",
                        $"Downloading '{progress.Id}' {progress.Version}: " +
                        $"{progress.BytesTransferred / 1_000_000.0:0.#} MB of {progress.TotalBytes / 1_000_000.0:0.#} MB.")))
                .ConfigureAwait(false);

            context.Log(
                status.IsUsable ? "INFO" : "WARN",
                $"Component '{status.Id}' (chosen folder): " +
                (status.IsUsable ? $"{status.Version} downloaded into {status.Path}" : status.Message));

            if (!status.IsUsable || string.IsNullOrWhiteSpace(status.Path))
            {
                return StartupStepResult.Failure(
                    $"The download of '{id}' into '{folder.Trim()}' failed. {status.Message} " +
                    "Retry, choose another folder, or import the component from a file on the Components page.");
            }

            paths[id] = status.Path;
        }

        context.Settings = context.Settings with { ComponentPaths = paths.Count > 0 ? paths : null };
        return StartupStepResult.Success;
    }

    private static readonly IReadOnlyDictionary<string, string> NoPaths =
        new Dictionary<string, string>(StringComparer.Ordinal);

    private static IComponentService BuildService(StartupContext context) =>
        ComponentServiceBuilder.Build(
            context.Storage!.ComponentsRoot,
            context.Settings!,
            GameStudio.Platform.Policy.MachinePolicy.Load(),
            context.Storage.StateRoot);
}
