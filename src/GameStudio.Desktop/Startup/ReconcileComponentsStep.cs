using GameStudio.Application;
using GameStudio.Platform.Policy;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Reconciles the components this build requires - for the database mode
/// the user selected - with what is on the machine: resolve first (policy
/// pin, user path, managed store, system discovery), acquire what is
/// missing and verifiable, health-check the results, then
/// garbage-collect old versions. A requirement conditioned on the managed
/// database is skipped entirely in external mode, so an external server
/// starts with zero components. A required component that ends up
/// unusable fails the pipeline with a message that points at the
/// recovery options of the setup wizard; the statuses land in the
/// startup context for the database step and the diagnostics view.
/// </summary>
public sealed class ReconcileComponentsStep : IStartupStep
{
    /// <summary>
    /// A Debug-only environment variable overriding the catalog
    /// verification public key, for local development and tests. Release
    /// builds ignore it; only the machine policy can pin a different
    /// trust root there.
    /// </summary>
    public const string CatalogPublicKeyVariable = "ENJIIN_CATALOG_PUBLIC_KEY";

    private readonly Func<StartupContext, Task<IReadOnlyList<ComponentStatus>>> _reconcile;

    /// <summary>Gets the step display name.</summary>
    public string Name => "Checking required components";

    /// <summary>
    /// Initializes the step with the default component service built from
    /// the embedded manifest, the machine policy and the catalog source.
    /// </summary>
    /// <param name="policyOverride">Replaces the loaded machine policy, for the --offline run modifier.</param>
    /// <param name="options">The reconcile options; the default is the automatic startup path, on which downloads run only under standing consent. The wizard and the unattended first run pass an explicit request.</param>
    public ReconcileComponentsStep(
        MachinePolicy? policyOverride = null,
        ComponentReconcileOptions? options = null)
        : this(context => ReconcileWithEmbeddedManifest(context, policyOverride, options))
    {
    }

    /// <summary>
    /// Initializes the step with a custom reconciliation, for tests.
    /// </summary>
    /// <param name="reconcile">Produces the component statuses for a startup context.</param>
    public ReconcileComponentsStep(Func<StartupContext, Task<IReadOnlyList<ComponentStatus>>> reconcile)
    {
        _reconcile = reconcile;
    }

    /// <inheritdoc />
    public async Task<StartupStepResult> RunAsync(StartupContext context)
    {
        if (context.Storage is null || context.Settings is null)
        {
            return StartupStepResult.Failure("Storage and settings must load before components can be reconciled.");
        }

        var statuses = await _reconcile(context).ConfigureAwait(false);
        context.ComponentStatuses = statuses;

        foreach (var status in statuses)
        {
            context.Log(
                status.IsUsable ? "INFO" : "WARN",
                $"Component '{status.Id}': {(status.IsUsable ? $"{status.Version} via {status.Origin}" : status.Message)}");
        }

        var missing = statuses.Where(status => !status.IsUsable).ToList();
        if (missing.Count > 0)
        {
            var first = missing[0];
            return StartupStepResult.Failure(
                $"A required component is not usable: '{first.Id}'. {first.Message} " +
                "Use the options below: point EnJiin at an existing installation, import the " +
                "component offline, or switch the database to an external server.");
        }

        return StartupStepResult.Success;
    }

    private static async Task<IReadOnlyList<ComponentStatus>> ReconcileWithEmbeddedManifest(
        StartupContext context,
        MachinePolicy? policyOverride = null,
        ComponentReconcileOptions? options = null)
    {
        var policy = policyOverride ?? MachinePolicy.Load();
        var settings = context.Settings!;
        var service = ComponentServiceBuilder.Build(
            context.Storage!.ComponentsRoot,
            settings,
            policy,
            context.Storage.StateRoot);

        // The automatic startup path reports download progress to the
        // file log, so a consented download is always visible.
        options ??= new ComponentReconcileOptions(
            DownloadExplicitlyRequested: false,
            Progress: new Progress<ComponentDownloadProgress>(progress =>
                context.Log(
                    "INFO",
                    $"Downloading '{progress.Id}' {progress.Version}: " +
                    $"{progress.BytesTransferred / 1_000_000.0:0.#} MB of {progress.TotalBytes / 1_000_000.0:0.#} MB.")));

        return await service.ReconcileAsync(settings.DatabaseMode, context.CancellationToken, options).ConfigureAwait(false);
    }
}
