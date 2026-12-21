namespace GameStudio.Components.Catalog;

/// <summary>
/// Verifies the detached signature of the component catalog. The
/// application ships the public key and only ever verifies; the private
/// key never leaves the release machine. Keeping the primitive behind an
/// interface lets the component library stay free of cryptography
/// packages (see ADR 0003) while the Ed25519 adapter lives in
/// GameStudio.Infrastructure.
/// </summary>
public interface ICatalogVerifier
{
    /// <summary>
    /// Verifies a signature over the exact catalog bytes.
    /// </summary>
    /// <param name="document">The catalog document as downloaded, byte for byte.</param>
    /// <param name="signature">The detached signature.</param>
    /// <returns>True when the signature is valid for the document.</returns>
    bool Verify(ReadOnlySpan<byte> document, ReadOnlySpan<byte> signature);
}

/// <summary>
/// Loads a signed catalog: the document is verified before it is parsed,
/// so a catalog that fails verification is never consulted.
/// </summary>
public static class SignedCatalog
{
    /// <summary>
    /// Verifies and parses a catalog document.
    /// </summary>
    /// <param name="document">The catalog bytes.</param>
    /// <param name="signature">The detached signature bytes.</param>
    /// <param name="verifier">The signature verifier with the embedded public key.</param>
    /// <returns>The verified catalog.</returns>
    /// <exception cref="InvalidCatalogException">The signature is invalid or the document is malformed.</exception>
    public static ComponentCatalog Load(byte[] document, byte[] signature, ICatalogVerifier verifier)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(verifier);

        if (!verifier.Verify(document, signature))
        {
            throw new InvalidCatalogException(
                "The component catalog signature is invalid. The catalog was not modified by its publisher, " +
                "or the embedded public key does not match it; nothing will be downloaded from this catalog.");
        }

        using var reader = new StreamReader(new MemoryStream(document));
        return ComponentCatalog.Parse(reader.ReadToEnd());
    }
}
