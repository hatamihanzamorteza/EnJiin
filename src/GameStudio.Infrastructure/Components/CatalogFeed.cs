using System.Net.Http;
using GameStudio.Platform.Policy;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// Resolves and loads the signed component catalog. The source URL comes
/// from the machine policy or the <c>ENJIIN_COMPONENT_CATALOG_URL</c>
/// environment variable; both fall back to the repository's rolling
/// <c>component-catalog</c> release, whose download URL never changes
/// and never depends on which release GitHub's <c>releases/latest</c>
/// points at (ADR 0020 - the latest-release redirect ignores
/// pre-releases, which once left every nightly install without a
/// catalog). The HTTP transport follows redirects. When the feed is
/// unreachable or unverified, the loader returns no catalog and the
/// run continues from the embedded baseline, the managed store, user
/// paths and system discovery. An unverified or unreachable catalog
/// is reported as absent, never as usable.
/// </summary>
public static class CatalogFeed
{
    /// <summary>The environment variable holding the catalog URL.</summary>
    public const string CatalogUrlVariable = "ENJIIN_COMPONENT_CATALOG_URL";

    /// <summary>
    /// The default catalog location: the rolling GitHub release tagged
    /// <c>component-catalog</c>, kept current by the catalog-publish
    /// workflow (weekly and whenever the catalog sources change). The
    /// URL is stable: it serves the newest catalog whatever the app's
    /// release channel is, and pre-release-only repositories still get
    /// a 200 instead of the 404 that <c>releases/latest</c> answers.
    /// </summary>
    public const string DefaultCatalogUrl =
        "https://github.com/hatamihanzamorteza/EnJiin/releases/download/component-catalog/component-catalog.json";

    /// <summary>
    /// Resolves the catalog URL: the machine policy outranks the
    /// environment variable; both fall back to the default. A
    /// configured URL must be HTTPS (or plain HTTP on the loopback
    /// interface, which the end-to-end proofs use); anything else -
    /// plain HTTP to a remote host, file, ftp - is refused: a URL the
    /// owner did not secure is treated as no feed, never silently
    /// replaced by the default.
    /// </summary>
    /// <param name="policy">The loaded machine policy.</param>
    /// <param name="environment">Reads environment variables; defaults to the process environment.</param>
    /// <returns>The catalog URL, or null when none is configured acceptably.</returns>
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
            return DefaultCatalogUrl;
        }

        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && IsAllowedSource(uri)
            ? uri.ToString()
            : null;
    }

    /// <summary>
    /// A catalog source must be HTTPS, or HTTP bound to this machine's
    /// loopback interface (the local test feed). Plain HTTP to a
    /// remote host would let anything on the network path substitute
    /// the feed; the signature still protects integrity, but the size
    /// and progress metadata and the availability of the feed are not
    /// worth the exposure.
    /// </summary>
    /// <param name="uri">The configured catalog URI.</param>
    /// <returns>True when the source scheme and host are acceptable.</returns>
    private static bool IsAllowedSource(Uri uri)
    {
        return uri.Scheme == Uri.UriSchemeHttps
            || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
    }

    /// <summary>
    /// Creates the loader for a given machine policy and environment
    /// accessor: a function the component service calls when it first
    /// needs the catalog. Unreachable, unparseable or unverified feeds
    /// answer null.
    /// </summary>
    /// <param name="policy">The machine policy; its catalog URL outranks the environment variable.</param>
    /// <param name="environment">Reads environment variables; defaults to the process environment.</param>
    /// <returns>A catalog loader for the component service.</returns>
    public static Func<CancellationToken, Task<CatalogDocument?>> CreateLoader(
        MachinePolicy? policy = null,
        Func<string, string?>? environment = null)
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
                using var transport = new GameStudio.Components.Acquisition.HttpDownloadTransport();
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
