using GameStudio.Application;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Loads the signed component catalog. The source URL comes from the
/// <c>ENJIIN_COMPONENT_CATALOG_URL</c> environment variable or the
/// equivalent machine-policy setting; until the release infrastructure
/// exists there is no default, so machines without a configured source
/// resolve components only from the managed store, user paths and system
/// discovery. An unverified or unreachable catalog is reported as absent,
/// never as usable.
/// </summary>
internal static class CatalogLoader
{
    /// <summary>The environment variable holding the catalog URL.</summary>
    public const string CatalogUrlVariable = "ENJIIN_COMPONENT_CATALOG_URL";

    /// <summary>
    /// Creates the loader for a given environment accessor.
    /// </summary>
    /// <param name="environment">Reads environment variables; defaults to the process environment.</param>
    /// <returns>A catalog loader for the component service.</returns>
    public static Func<CancellationToken, Task<CatalogDocument?>> Create(Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;

        return async cancellationToken =>
        {
            var url = environment(CatalogUrlVariable);
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                return null;
            }

            try
            {
                using var transport = new HttpDownloadTransport();
                using var documentStream = await transport.TryOpenAsync(uri.ToString(), 0, cancellationToken);
                if (documentStream is null)
                {
                    return null;
                }

                using var document = new MemoryStream();
                await documentStream.Stream.CopyToAsync(document, cancellationToken);

                using var signatureStream = await transport.TryOpenAsync(uri + ".sig", 0, cancellationToken);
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
