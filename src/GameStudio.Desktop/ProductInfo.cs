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
    /// catalog. PLACEHOLDER: an all-zero key never matches a real
    /// signature, so catalog downloads are rejected until the owner
    /// generates a key pair with tools/GameStudio.CatalogSigner and sets
    /// the real value here. The release workflow fails while the
    /// placeholder is in place.
    /// </summary>
    public const string CatalogPublicKey = "0000000000000000000000000000000000000000000000000000000000000000";

    private static string ReadInformationalVersion()
    {
        var attribute = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        return attribute?.InformationalVersion ?? Version;
    }
}
