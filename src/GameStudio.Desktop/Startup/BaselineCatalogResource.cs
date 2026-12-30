using GameStudio.Infrastructure.Components;

namespace GameStudio.Desktop.Startup;

/// <summary>
/// Reads the baseline component catalog embedded in this assembly. CI
/// embeds the freshly built, signed catalog of the same pipeline (the
/// build-catalog job restores it into <c>catalog/generated/</c> before
/// the build); a local checkout embeds the committed unsigned
/// development baseline instead. Either way the application always
/// carries a catalog, so a download works even when the online feed is
/// unreachable (ADR 0020) - the feed can only refresh the baseline.
/// </summary>
internal static class BaselineCatalogResource
{
    private const string DocumentName = "GameStudio.Desktop.component-catalog.baseline.json";
    private const string SignatureName = DocumentName + ".sig";

    /// <summary>
    /// Reads the embedded baseline catalog and its signature, when
    /// present.
    /// </summary>
    /// <returns>The document pair, or null when this build embeds none.</returns>
    public static CatalogDocument? Read()
    {
        var assembly = typeof(BaselineCatalogResource).Assembly;
        using var document = assembly.GetManifestResourceStream(DocumentName);
        if (document is null)
        {
            return null;
        }

        using var memory = new MemoryStream();
        document.CopyTo(memory);

        using var signature = assembly.GetManifestResourceStream(SignatureName);
        byte[]? signatureBytes = null;
        if (signature is not null)
        {
            using var signatureMemory = new MemoryStream();
            signature.CopyTo(signatureMemory);
            signatureBytes = signatureMemory.ToArray();
        }

        return new CatalogDocument(memory.ToArray(), signatureBytes);
    }
}
