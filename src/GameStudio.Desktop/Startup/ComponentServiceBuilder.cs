using GameStudio.Application;
using GameStudio.Components.Manifest;
using GameStudio.Infrastructure.Components;
using GameStudio.UI.Services;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Builds the component service exactly one way - the embedded
/// requirements manifest, the policy-driven catalog source, the pinned
/// trust root, real process and registry probes - so the startup
/// pipeline, the first-run wizard and the recovery flow all resolve
/// components by the same rules.
/// </summary>
internal static class ComponentServiceBuilder
{
    /// <summary>
    /// The component the managed local database uses; the only stateful
    /// component of this build, so the only one whose resolution binds
    /// to the cluster's major version.
    /// </summary>
    public const string DatabaseComponentId = "postgresql";

    /// <summary>
    /// Builds the production component service for a components root.
    /// </summary>
    /// <param name="componentsRoot">The root of the managed component store.</param>
    /// <param name="settings">The settings whose component paths, and standing download consents, participate in resolution.</param>
    /// <param name="policy">The machine policy; its catalog source, trust root, paths and download policy win.</param>
    /// <param name="stateRoot">The resolved state root; when given, an existing database cluster binds its component to the cluster's major version, because a data directory only opens with the major that created it.</param>
    /// <returns>The configured component service.</returns>
    public static ComponentService Build(
        string componentsRoot,
        AppSettings settings,
        GameStudio.Platform.Policy.MachinePolicy policy,
        string? stateRoot = null)
    {
        ArgumentNullException.ThrowIfNullOrWhiteSpace(componentsRoot);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(policy);

        return new ComponentService(
            LoadEmbeddedManifest(),
            CatalogFeed.CreateLoader(policy),
            new Ed25519CatalogVerifier(ResolveCatalogPublicKey(policy)),
            componentsRoot,
            policy,
            new GameStudio.Platform.Processes.SystemProcessRunner(),
            new GameStudio.Components.Resolution.PathCandidateExpander(
                new WindowsRegistryLookup()),
            MergeUserPaths(settings, policy),
            ResolveDatabaseMajorPin(stateRoot),
            new ComponentConsentContext(settings.ComponentConsents, policy.NormalizedComponentDownloadPolicy()),
            baselineProvider: BaselineCatalogResource.Read);
    }

    /// <summary>
    /// The major version pin of the database component, from the
    /// cluster's own <c>PG_VERSION</c>: nothing - not a newer major on
    /// the machine, not a policy pin, not a download - may hand the
    /// database binaries of another major than its data directory.
    /// </summary>
    /// <param name="stateRoot">The resolved state root; null resolves without the pin.</param>
    /// <returns>Component ids pinned to their data's major version, or null when no cluster exists.</returns>
    internal static IReadOnlyDictionary<string, int>? ResolveDatabaseMajorPin(string? stateRoot)
    {
        if (string.IsNullOrWhiteSpace(stateRoot))
        {
            return null;
        }

        var major = GameStudio.Infrastructure.Database.PostgresCluster.TryReadMajor(
            GameStudio.Infrastructure.Database.PostgresCluster.GetDataDirectory(stateRoot));
        return major is { } pinnedMajor
            ? new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [DatabaseComponentId] = pinnedMajor,
            }
            : null;
    }

    /// <summary>
    /// The version range of the database component in the embedded
    /// manifest, which a brand-new cluster is pinned to.
    /// </summary>
    /// <returns>The range, or null when the manifest declares no such requirement.</returns>
    internal static GameStudio.Components.Model.VersionRange? EmbeddedDatabaseRange()
    {
        var requirement = LoadEmbeddedManifest().Find(
            GameStudio.Components.Model.ComponentId.Parse(DatabaseComponentId));
        return requirement?.Range;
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
        var development = Environment.GetEnvironmentVariable(ReconcileComponentsStep.CatalogPublicKeyVariable);
        if (!string.IsNullOrWhiteSpace(development) && IsHexKey(development))
        {
            return development.Trim().ToLowerInvariant();
        }
#endif

        return ProductInfo.CatalogPublicKey;
    }

    /// <summary>
    /// Merges the user-chosen component directories with the
    /// administrator's: the machine policy wins where both name the same
    /// component.
    /// </summary>
    /// <param name="settings">The loaded user settings.</param>
    /// <param name="policy">The machine policy.</param>
    /// <returns>Component directories by id, or null when nobody chose any.</returns>
    internal static IReadOnlyDictionary<string, string>? MergeUserPaths(
        AppSettings settings,
        GameStudio.Platform.Policy.MachinePolicy policy)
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

    private static bool IsHexKey(string text)
    {
        return text.Trim().Length == 64 && text.Trim().All(Uri.IsHexDigit);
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
