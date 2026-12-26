using System.Text.RegularExpressions;

namespace GameStudio.Platform.Security;

/// <summary>
/// Removes secrets from text before it is shown in dialogs or written to
/// diagnostics bundles. Covers connection-string passwords, authorization
/// headers and long bearer tokens; the patterns are deliberately broad
/// because a missed secret is worse than an over-redacted string.
/// </summary>
public static partial class SecretRedactor
{
    /// <summary>Replaces every secret-looking substring with <c>[redacted]</c>.</summary>
    /// <param name="text">The text to redact; null becomes an empty string.</param>
    /// <returns>The redacted text.</returns>
    public static string Redact(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var redacted = ConnectionPasswordRegex().Replace(text, "$1=[redacted]");
        redacted = AuthorizationHeaderRegex().Replace(redacted, "$1[redacted]");
        redacted = BearerTokenRegex().Replace(redacted, "$1[redacted]");
        return redacted;
    }

    [GeneratedRegex("(?i)(password|pwd)\\s*=\\s*[^;\\s\"]+")]
    private static partial Regex ConnectionPasswordRegex();
    [GeneratedRegex("(?i)(authorization\\s*:\\s*)(?:bearer\\s+)?[A-Za-z0-9\\-._~+/]+=*")]
    private static partial Regex AuthorizationHeaderRegex();

    [GeneratedRegex("(?i)(bearer\\s+)[A-Za-z0-9\\-._~+/]{16,}=*")]
    private static partial Regex BearerTokenRegex();
}
