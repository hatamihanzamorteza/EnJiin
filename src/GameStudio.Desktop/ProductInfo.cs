using System.Reflection;

namespace GameStudio.Desktop;

/// <summary>
/// Product identity shown in About, diagnostics and crash dialogs. The
/// informational version comes from MinVer's git-tag-derived build
/// version, the same value that names the installer and the feed entry.
/// </summary>
public static class ProductInfo
{
    private static readonly Lazy<string> Informational = new(ReadInformationalVersion);

    /// <summary>Gets the assembly version, for example <c>0.2.1</c>.</summary>
    public static string Version { get; } =
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Gets the full version including pre-release and build metadata.</summary>
    public static string InformationalVersion => Informational.Value;

    /// <summary>Gets the product display name.</summary>
    public const string ProductName = "EnJiin";

    /// <summary>
    /// The hex-encoded Ed25519 public key that verifies the component
    /// catalog. The matching private key exists only as the repository's
    /// <c>CATALOG_SIGNING_KEY</c> secret and signs the catalog inside the
    /// release pipeline; the pair was generated with
    /// tools/GameStudio.CatalogSigner. Rotation: generate a new pair,
    /// replace this constant, update the secret and publish one release
    /// whose catalog both keys verify - see docs/adr/0010.
    /// </summary>
    public const string CatalogPublicKey = "ba3ba13991c6e543c23a9f41732b22d6169583fa0861bd69e6213497a6a92e8f";

    private static string ReadInformationalVersion()
    {
        var attribute = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        return attribute?.InformationalVersion ?? Version;
    }
}
