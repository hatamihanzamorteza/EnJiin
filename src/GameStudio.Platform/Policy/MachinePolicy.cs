using System.Text.Json;
using GameStudio.Platform.Storage;

namespace GameStudio.Platform.Policy;

/// <summary>
/// Machine-level configuration IT administrators can set to lock down how
/// EnJiin behaves in a managed environment. Values here always outrank user
/// settings. Loaded from a JSON file at an OS-specific machine location:
/// <c>%ProgramData%\EnJiin\policy.json</c> on Windows,
/// <c>/Library/Application Support/EnJiin/policy.json</c> on macOS and
/// <c>/etc/enjiin/policy.json</c> on Linux.
/// </summary>
/// <param name="SchemaVersion">The schema version of the policy file.</param>
/// <param name="UpdateMode">Forces the update behaviour: automatic, prompt, manual or disabled.</param>
/// <param name="UpdateChannel">Forces the update channel: stable, beta or nightly.</param>
/// <param name="UpdateFeedUrl">Overrides the update feed URL.</param>
/// <param name="ComponentMirrorUrl">Overrides the component download mirror.</param>
/// <param name="ComponentCatalogUrl">Overrides the component catalog URL.</param>
/// <param name="ProxyUrl">Sets an outbound HTTP proxy for downloads and update checks.</param>
/// <param name="Offline">When true, no network access is attempted at all.</param>
/// <param name="StateRoot">Pins the state root.</param>
/// <param name="ComponentsRoot">Pins the component store root.</param>
/// <param name="WorkspaceRoot">Pins the workspace root.</param>
/// <param name="PinnedComponents">Maps a component id to an exact required version.</param>
/// <param name="ComponentPaths">Maps a component id to a directory to use instead of discovery, outranking the user's settings.</param>
/// <param name="CatalogPublicKey">Overrides the embedded catalog verification public key (64 hex characters), so IT can pin a different trust root; never settable by a user-level environment variable in release builds.</param>
/// <param name="ComponentDownloadPolicy">Forces the component download behaviour: "allow" (never ask), "ask" (always ask) or "deny" (never download); unset means the user's standing consents decide.</param>
/// <param name="AllowUnsignedBaseline">When true, an unsigned embedded baseline catalog (a development build) is accepted; a release build never trusts one without this policy.</param>
public sealed record MachinePolicy(
    int? SchemaVersion,
    string? UpdateMode,
    string? UpdateChannel,
    string? UpdateFeedUrl,
    string? ComponentMirrorUrl,
    string? ProxyUrl,
    bool? Offline,
    string? StateRoot,
    string? ComponentsRoot,
    string? WorkspaceRoot,
    IReadOnlyDictionary<string, string>? PinnedComponents,
    string? ComponentCatalogUrl = null,
    IReadOnlyDictionary<string, string>? ComponentPaths = null,
    string? CatalogPublicKey = null,
    string? ComponentDownloadPolicy = null,
    bool? AllowUnsignedBaseline = null)
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// The policy's forced component download behaviour normalized to a
    /// lower-case word, or null when the policy does not force one.
    /// </summary>
    /// <returns>"allow", "ask", "deny", or null.</returns>
    public string? NormalizedComponentDownloadPolicy()
    {
        return string.IsNullOrWhiteSpace(ComponentDownloadPolicy)
            ? null
            : ComponentDownloadPolicy.Trim().ToLowerInvariant();
    }

    /// <summary>Gets a policy with no values set; it overrides nothing.</summary>
    public static MachinePolicy None { get; } = new(
        null, null, null, null, null, null, null, null, null, null, null);

    /// <summary>
    /// Loads the machine policy from the OS-specific location, returning
    /// <see cref="None"/> when the file does not exist or cannot be read.
    /// </summary>
    /// <returns>The loaded policy, or <see cref="None"/>.</returns>
    public static MachinePolicy Load()
    {
        var path = GetPolicyFilePath();
        if (!File.Exists(path))
        {
            return None;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var policy = JsonSerializer.Deserialize<MachinePolicy>(stream, SerializerOptions);
            return policy ?? None;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return None;
        }
    }

    /// <summary>
    /// Gets the OS-specific policy file path.
    /// </summary>
    /// <returns>The absolute path an administrator places the policy file at.</returns>
    public static string GetPolicyFilePath()
    {
        if (OperatingSystem.IsWindows())
        {
            var programData = Environment.GetFolderPath(
                Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolderOption.DoNotVerify);
            return Path.Combine(string.IsNullOrWhiteSpace(programData)
                ? "C:\\ProgramData"
                : programData, "EnJiin", "policy.json");
        }

        if (OperatingSystem.IsMacOS())
        {
            return "/Library/Application Support/EnJiin/policy.json";
        }

        return "/etc/enjiin/policy.json";
    }
}
