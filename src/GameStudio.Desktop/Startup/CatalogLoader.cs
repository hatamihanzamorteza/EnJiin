using GameStudio.Components.Acquisition;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Loads the signed component catalog. The source URL comes from the
/// machine policy or the <c>ENJIIN_COMPONENT_CATALOG_URL</c> environment
/// variable; both fall back to this repository's latest GitHub release
/// asset, whose download URL redirects to the actual file (the HTTP
/// transport follows redirects). While the repository is private the
/// default URL answers 404/403, which means "feed unavailable": the
/// loader returns no catalog and the run continues from the managed
/// store, user paths and system discovery. An unverified or
/// unreachable catalog is reported as absent, never as usable.
/// </summary>
internal static class CatalogLoader
{
    /// <summary>The environment variable holding the catalog URL.</summary>
    public const string CatalogUrlVariable = "ENJIIN_COMPONENT_CATALOG_URL";

    /// <summary>
    /// A Debug-only environment variable overriding the catalog
    /// verification public key, for local development and tests. Release
    /// builds ignore it; only the machine policy can pin a different
    /// trust root there.
    /// </summary>
    public const string CatalogPublicKeyVariable = "ENJIIN_CATALOG_PUBLIC_KEY";

    /// <summary>
    /// The default catalog location: the latest release of this
    /// repository, where release.yml uploads component-catalog.json and
    /// its .sig beside it.
    /// </summary>
    public const string DefaultCatalogUrl =
        "https://github.com/hatamihanzamorteza/EnJiin/releases/latest/download/component-catalog.json";

    /// <summary>
    /// Resolves the catalog URL: the machine policy outranks the
    /// environment variable, which outranks the default.
    /// </summary>
    /// <param name="policy">The loaded machine policy.</param>
    /// <param name="environment">Reads environment variables; defaults to the process environment.</param>
    /// <returns>The catalog URL, or null when none is configured.</returns>
    public static string? ResolveUrl(MachinePolicy? policy = null, Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;

        var url = policy?.ComponentCatalogUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            url = environment(CatalogUrlVariable);
        }

        if (string.IsNullOrWhiteSpace(url))
        {
            url = DefaultCatalogUrl;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.ToString() : null;
    }

    /// <summary>
    /// Creates the loader for a given machine policy and environment
    /// accessor.
    /// </summary>
    /// <param name="policy">The machine policy; its catalog URL outranks the environment variable.</param>
    /// <param name="environment">Reads environment variables; defaults to the process environment.</param>
    /// <returns>A catalog loader for the component service.</returns>
    public static Func<CancellationToken, Task<CatalogDocument?>> Create(MachinePolicy? policy = null, Func<string, string?>? environment = null)
    {
        var url = ResolveUrl(policy, environment);

        return async cancellationToken =>
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return null;
            }

            try
            {
                using var transport = new HttpDownloadTransport();
                using var documentStream = await transport.TryOpenAsync(url, 0, cancellationToken);
                if (documentStream is null)
                {
                    return null;
                }

                using var document = new MemoryStream();
                await documentStream.Stream.CopyToAsync(document, cancellationToken);

                using var signatureStream = await transport.TryOpenAsync(url + ".sig", 0, cancellationToken);
                if (signatureStream is null)
                {
                    return null;
                }

                using var signature = new MemoryStream();
                await signatureStream.Stream.CopyToAsync(signature, cancellationToken);

                if (signature.Length != 64)
                {
                    return null;
                }

                return new CatalogDocument(document.ToArray(), signature.ToArray());
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException)
            {
                return null;
            }
        };
    }
}
