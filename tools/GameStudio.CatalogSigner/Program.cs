using GameStudio.Infrastructure.Components;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Security;

namespace GameStudio.CatalogSigner;

/// <summary>
/// Signs the component catalog offline. Run on the publisher machine:
///
///   dotnet run --project tools/GameStudio.CatalogSigner -- keygen
///   dotnet run --project tools/GameStudio.CatalogSigner -- sign catalog.json catalog.sig --key signing-key.txt
///   dotnet run --project tools/GameStudio.CatalogSigner -- verify catalog.json catalog.sig --public-key <hex>
///
/// The key file holds the private key as 64 hex characters. The public
/// key (the other 64 hex characters) goes into the application's build
/// configuration; it is printed by "keygen" and by "public".
/// </summary>
public static class Program
{
    /// <summary>The tool entry point.</summary>
    /// <param name="args">keygen | public &lt;keyfile&gt; | sign &lt;catalog&gt; &lt;signature&gt; [--key &lt;file&gt;] | verify &lt;catalog&gt; &lt;signature&gt; --public-key &lt;hex|keyfile&gt;.</param>
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0)
            {
                PrintUsage();
                return 2;
            }

            switch (args[0].ToLowerInvariant())
            {
                case "keygen":
                    Keygen();
                    return 0;

                case "public":
                    if (args.Length < 2)
                    {
                        PrintUsage();
                        return 2;
                    }

                    Console.WriteLine(PublicHex(ReadKey(args[1])));
                    return 0;

                case "sign":
                    return Sign(args);

                case "verify":
                    return Verify(args);

                default:
                    PrintUsage();
                    return 2;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }

    private static int Sign(string[] args)
    {
        if (args.Length < 3)
        {
            PrintUsage();
            return 2;
        }

        var catalogPath = args[1];
        var signaturePath = args[2];
        var keyPath = OptionValue(args, "--key") ?? "signing-key.txt";

        if (!File.Exists(catalogPath))
        {
            Console.Error.WriteLine($"Catalog not found: {catalogPath}");
            return 1;
        }

        var privateKeyHex = ReadKey(keyPath);
        var document = File.ReadAllBytes(catalogPath);

        var signature = SignEd25519(document, privateKeyHex);
        File.WriteAllBytes(signaturePath, signature);

        // Fail closed: verify the signature we just wrote against the
        // public key before anyone relies on it.
        var publicHex = PublicHex(privateKeyHex);
        var verifier = new Ed25519CatalogVerifier(publicHex);
        if (!verifier.Verify(document, signature))
        {
            Console.Error.WriteLine("The signature failed self-verification; nothing was published.");
            File.Delete(signaturePath);
            return 1;
        }

        Console.WriteLine($"Signed {catalogPath} -> {signaturePath} ({signature.Length} bytes).");
        Console.WriteLine($"Public key: {publicHex}");
        return 0;
    }

    private static int Verify(string[] args)
    {
        if (args.Length < 3)
        {
            PrintUsage();
            return 2;
        }

        var catalogPath = args[1];
        var signaturePath = args[2];
        var publicValue = OptionValue(args, "--public-key");

        if (!File.Exists(catalogPath) || !File.Exists(signaturePath))
        {
            Console.Error.WriteLine($"Catalog or signature not found: {catalogPath}, {signaturePath}");
            return 1;
        }

        if (string.IsNullOrWhiteSpace(publicValue))
        {
            Console.Error.WriteLine("Pass the public key with --public-key <hex> (or a key file path).");
            return 2;
        }

        // The public key arrives either as 64 hex characters or as a
        // file holding them (the public half of the pair, or a key file).
        string publicHex;
        if (publicValue.Length == 64 && publicValue.All(Uri.IsHexDigit))
        {
            publicHex = publicValue.ToLowerInvariant();
        }
        else if (File.Exists(publicValue))
        {
            publicHex = ReadKey(publicValue);
        }
        else
        {
            Console.Error.WriteLine($"'{publicValue}' is neither 64 hex characters nor an existing key file.");
            return 2;
        }

        var document = File.ReadAllBytes(catalogPath);
        var signature = File.ReadAllBytes(signaturePath);
        var verifier = new Ed25519CatalogVerifier(publicHex);
        if (!verifier.Verify(document, signature))
        {
            Console.Error.WriteLine($"The signature on {catalogPath} does NOT verify with the given public key.");
            return 1;
        }

        Console.WriteLine($"{catalogPath} verifies with public key {publicHex}.");
        return 0;
    }

    private static void Keygen()
    {
        var generator = new Ed25519KeyPairGenerator();
        generator.Init(new Ed25519KeyGenerationParameters(new SecureRandom()));
        var keyPair = generator.GenerateKeyPair();

        var privateHex = Convert.ToHexString(((Ed25519PrivateKeyParameters)keyPair.Private).GetEncoded()).ToLowerInvariant();
        var publicHex = Convert.ToHexString(((Ed25519PublicKeyParameters)keyPair.Public).GetEncoded()).ToLowerInvariant();

        Console.WriteLine($"Private key (keep offline, never commit): {privateHex}");
        Console.WriteLine($"Public key  (embed in the application):    {publicHex}");
    }

    private static byte[] SignEd25519(byte[] document, string privateKeyHex)
    {
        var privateKey = new Ed25519PrivateKeyParameters(Convert.FromHexString(privateKeyHex), 0);
        var signer = new Ed25519Signer();
        signer.Init(forSigning: true, privateKey);
        signer.BlockUpdate(document, 0, document.Length);
        return signer.GenerateSignature();
    }

    private static string PublicHex(string privateKeyHex)
    {
        var privateKey = new Ed25519PrivateKeyParameters(Convert.FromHexString(privateKeyHex), 0);
        return Convert.ToHexString(privateKey.GeneratePublicKey().GetEncoded()).ToLowerInvariant();
    }

    private static string ReadKey(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"Key file not found: {path}. Pass the private key file with --key, " +
                "or generate one with the 'keygen' command.");
        }

        var key = File.ReadAllText(path).Trim();
        if (key.Length != 64 || !key.All(Uri.IsHexDigit))
        {
            throw new InvalidOperationException("The key file must contain exactly 64 hex characters.");
        }

        return key.ToLowerInvariant();
    }

    private static string? OptionValue(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.Ordinal))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage:");
        Console.WriteLine("  keygen");
        Console.WriteLine("  public <key-file>");
        Console.WriteLine("  sign <catalog.json> <catalog.sig> [--key <key-file>]");
        Console.WriteLine("  verify <catalog.json> <catalog.sig> --public-key <hex | key-file>");
    }
}
