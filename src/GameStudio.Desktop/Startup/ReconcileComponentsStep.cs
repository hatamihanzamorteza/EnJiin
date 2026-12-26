using GameStudio.Application;
using GameStudio.Components.Manifest;
using GameStudio.Infrastructure.Components;
using GameStudio.UI.Services;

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
/// recovery options of the startup failure window; the statuses land in
/// the startup context for the database step and the diagnostics view.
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
    public ReconcileComponentsStep(GameStudio.Platform.Policy.MachinePolicy? policyOverride = null)
        : this(context => ReconcileWithEmbeddedManifest(context, policyOverride))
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
                "Use the options below: point EnJiin at an existing installation, import the " +
                "component offline, or switch the database to an external server.");
        }

        return StartupStepResult.Success;
    }

    private static async Task<IReadOnlyList<ComponentStatus>> ReconcileWithEmbeddedManifest(
        StartupContext context,
        GameStudio.Platform.Policy.MachinePolicy? policyOverride = null)
    {
        var manifest = LoadEmbeddedManifest();
        var policy = policyOverride ?? GameStudio.Platform.Policy.MachinePolicy.Load();
        var settings = context.Settings!;

        var service = new ComponentService(
            manifest,
            GameStudio.Infrastructure.Components.CatalogFeed.CreateLoader(policy),
            new Ed25519CatalogVerifier(ResolveCatalogPublicKey(policy)),
            context.Storage!.ComponentsRoot,
            policy,
            new GameStudio.Platform.Processes.SystemProcessRunner(),
            new GameStudio.Components.Resolution.PathCandidateExpander(
                new GameStudio.Infrastructure.Components.WindowsRegistryLookup()),
            MergeUserPaths(settings, policy));

        return await service.ReconcileAsync(settings.DatabaseMode, context.CancellationToken);
    }

    /// <summary>
    /// The public key that verifies the component catalog: the machine
    /// policy can pin its own (the e2e tests' throwaway keys go through
    /// that seam); a Debug-only environment variable exists for local
    /// development. Release builds never accept a user-level override of
    /// the trust root - only the embedded key or the policy's.
    /// </summary>
    /// <param name="policy">The loaded machine policy.</param>
    /// <returns>The 64-hex-character public key to verify with.</returns>
    internal static string ResolveCatalogPublicKey(GameStudio.Platform.Policy.MachinePolicy policy)
    {
        var key = policy.CatalogPublicKey;
        if (!string.IsNullOrWhiteSpace(key) && IsHexKey(key))
        {
            return key.Trim().ToLowerInvariant();
        }

#if DEBUG
        var development = Environment.GetEnvironmentVariable(CatalogPublicKeyVariable);
        if (!string.IsNullOrWhiteSpace(development) && IsHexKey(development))
        {
            return development.Trim().ToLowerInvariant();
        }
#endif

        return ProductInfo.CatalogPublicKey;
    }

    private static bool IsHexKey(string text)
    {
        return text.Trim().Length == 64 && text.Trim().All(Uri.IsHexDigit);
    }

    /// <summary>
    /// Merges the user-chosen component directories with the
    /// administrator's: the machine policy wins where both name the same
    /// component.
    /// </summary>
    /// <param name="settings">The loaded user settings.</param>
    /// <param name="policy">The machine policy.</param>
    /// <returns>Component directories by id, or null when nobody chose any.</returns>
    internal static IReadOnlyDictionary<string, string>? MergeUserPaths(AppSettings settings, GameStudio.Platform.Policy.MachinePolicy policy)
    {
        var merged = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (id, path) in settings.ComponentPaths ?? EmptyPaths)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                merged[id] = path;
            }
        }

        foreach (var (id, path) in policy.ComponentPaths ?? EmptyPaths)
        {
            if (!string.IsNullOrWhiteSpace(path))
            {
                merged[id] = path;
            }
        }

        return merged.Count == 0 ? null : merged;
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyPaths =
        new Dictionary<string, string>();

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
