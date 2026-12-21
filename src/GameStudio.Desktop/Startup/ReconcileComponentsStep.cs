using GameStudio.Application;
using GameStudio.Components.Manifest;
using GameStudio.Infrastructure.Components;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Reconciles the components this build requires with what is on the
/// machine: resolve first (policy pin, user path, managed store, system
/// discovery), acquire what is missing and verifiable, health-check the
/// results, then garbage-collect old versions. A required component that
/// ends up unusable fails the pipeline with an actionable message; the
/// statuses land in the startup context for the database step and the
/// diagnostics view.
/// </summary>
public sealed class ReconcileComponentsStep : IStartupStep
{
    private readonly Func<StartupContext, Task<IReadOnlyList<ComponentStatus>>> _reconcile;

    /// <summary>Gets the step display name.</summary>
    public string Name => "Checking required components";

    /// <summary>
    /// Initializes the step with the default component service built from
    /// the embedded manifest, the machine policy and the catalog source.
    /// </summary>
    public ReconcileComponentsStep()
        : this(ReconcileWithEmbeddedManifest)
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
        if (context.Storage is null)
        {
            return StartupStepResult.Failure("Storage must be resolved before components can be reconciled.");
        }

        var statuses = await _reconcile(context);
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
                "Open Settings, install it, import it offline, or point the application at an " +
                "existing installation.");
        }

        return StartupStepResult.Success;
    }

    private static async Task<IReadOnlyList<ComponentStatus>> ReconcileWithEmbeddedManifest(StartupContext context)
    {
        var manifest = LoadEmbeddedManifest();
        var policy = GameStudio.Platform.Policy.MachinePolicy.Load();

        var service = new ComponentService(
            manifest,
            CatalogLoader.Create(),
            new Ed25519CatalogVerifier(ProductInfo.CatalogPublicKey),
            context.Storage!.ComponentsRoot,
            policy,
            new GameStudio.Platform.Processes.SystemProcessRunner());

        return await service.ReconcileAsync(context.CancellationToken);
    }

    private static RequirementsManifest LoadEmbeddedManifest()
    {
        var assembly = typeof(ReconcileComponentsStep).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith("components.manifest.json", StringComparison.Ordinal));

        if (resourceName is null)
        {
            throw new InvalidManifestException(
                "The embedded requirements manifest is missing from this build; it cannot be shipped.");
        }

        using var stream = assembly.GetManifestResourceStream(resourceName)!;
        using var reader = new StreamReader(stream);
        return RequirementsManifest.Parse(reader.ReadToEnd());
    }
}
