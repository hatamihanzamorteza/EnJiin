using GameStudio.Infrastructure.Components;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

public class Ed25519CatalogVerifierTests
{
    private static (string PrivateHex, string PublicHex) NewKeyPair()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var keyPair = generator.GenerateKeyPair();

        var privateHex = Convert.ToHexString(((Ed25519PrivateKeyParameters)keyPair.Private).GetEncoded()).ToLowerInvariant();
        var publicHex = Convert.ToHexString(((Ed25519PublicKeyParameters)keyPair.Public).GetEncoded()).ToLowerInvariant();
        return (privateHex, publicHex);
    }

    private static byte[] Sign(byte[] document, string privateHex)
    {
        var privateKey = new Ed25519PrivateKeyParameters(Convert.FromHexString(privateHex), 0);
        var signer = new Ed25519Signer();
        signer.Init(forSigning: true, privateKey);
        signer.BlockUpdate(document, 0, document.Length);
        return signer.GenerateSignature();
    }

    [Fact]
    public void A_signature_by_the_offline_key_verifies()
    {
        var (privateHex, publicHex) = NewKeyPair();
        var document = "the component catalog, byte for byte"u8.ToArray();
        var signature = Sign(document, privateHex);

        var verifier = new Ed25519CatalogVerifier(publicHex);

        Assert.True(verifier.Verify(document, signature));
    }

    [Fact]
    public void A_modified_document_does_not_verify()
    {
        var (privateHex, publicHex) = NewKeyPair();
        var document = "the component catalog"u8.ToArray();
        var signature = Sign(document, privateHex);

        var verifier = new Ed25519CatalogVerifier(publicHex);
        var tampered = "the component catalog "u8.ToArray();

        Assert.False(verifier.Verify(tampered, signature));
    }

    [Fact]
    public void A_signature_by_a_different_key_does_not_verify()
    {
        var (signingHex, _) = NewKeyPair();
        var (_, otherPublicHex) = NewKeyPair();
        var document = "the component catalog"u8.ToArray();
        var signature = Sign(document, signingHex);

        var verifier = new Ed25519CatalogVerifier(otherPublicHex);

        Assert.False(verifier.Verify(document, signature));
    }

    [Fact]
    public void A_wrong_length_signature_is_rejected_without_throwing()
    {
        var (_, publicHex) = NewKeyPair();
        var verifier = new Ed25519CatalogVerifier(publicHex);

        Assert.False(verifier.Verify("catalog"u8.ToArray(), new byte[63]));
        Assert.False(verifier.Verify("catalog"u8.ToArray(), new byte[65]));
    }

    [Fact]
    public void The_constructor_rejects_malformed_keys()
    {
        Assert.Throws<ArgumentException>(() => new Ed25519CatalogVerifier("too short"));
        Assert.Throws<ArgumentException>(() => new Ed25519CatalogVerifier(new byte[31]));
    }
}
