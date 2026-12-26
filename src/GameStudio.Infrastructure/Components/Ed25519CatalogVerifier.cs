using GameStudio.Components.Catalog;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace GameStudio.Infrastructure.Components;

/// <summary>
/// Ed25519 verification of the component catalog, using BouncyCastle.
/// The public key is embedded at construction; the private counterpart
/// never leaves the publisher (see ADR 0003). The BCL has no Ed25519,
/// which is why this adapter exists at all.
/// </summary>
public sealed class Ed25519CatalogVerifier : ICatalogVerifier
{
    private readonly Ed25519PublicKeyParameters? _publicKey;

    /// <summary>
    /// Initializes the verifier with the raw 32-byte public key.
    /// </summary>
    /// <param name="publicKey">The publisher's Ed25519 public key bytes.</param>
    public Ed25519CatalogVerifier(ReadOnlySpan<byte> publicKey)
    {
        if (publicKey.Length != 32)
        {
            throw new ArgumentException("The Ed25519 public key must be exactly 32 bytes.", nameof(publicKey));
        }

        _publicKey = TryCreateKey(publicKey.ToArray());
    }

    /// <summary>
    /// Initializes the verifier from a hex-encoded public key, the form
    /// the build configuration and the catalog signer tool use.
    /// </summary>
    /// <param name="publicKeyHex">64 hex characters.</param>
    public Ed25519CatalogVerifier(string publicKeyHex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicKeyHex);

        if (publicKeyHex.Length != 64)
        {
            throw new ArgumentException("The hex-encoded Ed25519 public key must be 64 characters.", nameof(publicKeyHex));
        }

        var bytes = Convert.FromHexString(publicKeyHex);
        _publicKey = TryCreateKey(bytes);
    }

    /// <summary>
    /// Parses a key, treating one that BouncyCastle rejects (the
    /// all-zero placeholder, a corrupt value) as no key at all: every
    /// verification then fails closed instead of the constructor
    /// throwing, so a placeholder key degrades to "no catalog" rather
    /// than a startup crash.
    /// </summary>
    private static Ed25519PublicKeyParameters? TryCreateKey(byte[] bytes)
    {
        try
        {
            return new Ed25519PublicKeyParameters(bytes);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public bool Verify(ReadOnlySpan<byte> document, ReadOnlySpan<byte> signature)
    {
        if (_publicKey is null || signature.Length != 64)
        {
            return false;
        }

        try
        {
            var signer = new Ed25519Signer();
            signer.Init(forSigning: false, _publicKey);
            signer.BlockUpdate(document.ToArray(), 0, document.Length);
            return signer.VerifySignature(signature.ToArray());
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return false;
        }
    }
}
