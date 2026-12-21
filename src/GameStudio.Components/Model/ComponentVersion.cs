using System.Globalization;

namespace GameStudio.Components.Model;

/// <summary>
/// A semantic version as defined by semver.org 2.0.0: three numeric
/// fields plus an optional pre-release suffix. Build metadata is
/// accepted on parse and ignored on comparison, per the specification.
/// </summary>
/// <param name="Major">The major version.</param>
/// <param name="Minor">The minor version.</param>
/// <param name="Patch">The patch version.</param>
/// <param name="Prerelease">The dot-separated pre-release identifiers, or null for a release.</param>
public sealed record ComponentVersion(
    int Major,
    int Minor,
    int Patch,
    string? Prerelease) : IComparable<ComponentVersion>
{
    /// <summary>
    /// Parses a semantic version string.
    /// </summary>
    /// <param name="text">The version, for example <c>17.5.1</c> or <c>18.0.0-rc.1</c>.</param>
    /// <returns>The parsed version.</returns>
    /// <exception cref="ArgumentException">The string is not a valid semantic version.</exception>
    public static ComponentVersion Parse(string? text)
    {
        if (!TryParse(text, out var version))
        {
            throw new ArgumentException($"'{text}' is not a valid semantic version.", nameof(text));
        }

        return version;
    }

    /// <summary>
    /// Attempts to parse a semantic version string.
    /// </summary>
    /// <param name="text">The version string.</param>
    /// <param name="version">The parsed version; only meaningful when true is returned.</param>
    /// <returns>True when the string is a valid semantic version.</returns>
    public static bool TryParse(string? text, out ComponentVersion version)
    {
        version = new ComponentVersion(0, 0, 0, null);

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        string core = text!;
        string? buildMetadata = null;

        var plus = core.IndexOf('+');
        if (plus >= 0)
        {
            buildMetadata = core[(plus + 1)..];
            core = core[..plus];
            if (buildMetadata.Length == 0
                || !buildMetadata.All(c => IsValidIdentifier(c) || c == '.'))
            {
                return false;
            }
        }

        string? prerelease = null;
        var dash = core.IndexOf('-');
        if (dash >= 0)
        {
            prerelease = core[(dash + 1)..];
            core = core[..dash];
            if (prerelease.Length == 0)
            {
                return false;
            }
        }

        var parts = core.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        if (!TryParseNumber(parts[0], out var major)
            || !TryParseNumber(parts[1], out var minor)
            || !TryParseNumber(parts[2], out var patch))
        {
            return false;
        }

        if (prerelease is not null)
        {
            var identifiers = prerelease.Split('.');
            if (identifiers.Any(identifier => identifier.Length == 0
                    || (!identifier.All(char.IsAsciiDigit) && !identifier.All(IsValidIdentifier))))
            {
                return false;
            }
        }

        version = new ComponentVersion(major, minor, patch, prerelease);
        return true;
    }

    /// <summary>
    /// Attempts to parse a version the way external tools print them:
    /// full semantic versions pass through, and one- or two-part versions
    /// are zero-padded (<c>17.5</c> becomes <c>17.5.0</c>).
    /// </summary>
    /// <param name="text">The version text from a probe output.</param>
    /// <param name="version">The parsed version; only meaningful when true is returned.</param>
    /// <returns>True when the text could be interpreted as a version.</returns>
    public static bool TryParseLoose(string? text, out ComponentVersion version)
    {
        if (TryParse(text, out version))
        {
            return true;
        }

        version = new ComponentVersion(0, 0, 0, null);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text!.Split('.');
        if (parts.Length is < 1 or > 2)
        {
            return false;
        }

        var numbers = new List<int>(3);
        foreach (var part in parts)
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                || number < 0
                || (part != "0" && part.StartsWith('0')))
            {
                return false;
            }

            numbers.Add(number);
        }

        while (numbers.Count < 3)
        {
            numbers.Add(0);
        }

        version = new ComponentVersion(numbers[0], numbers[1], numbers[2], null);
        return true;
    }

    /// <inheritdoc />
    public int CompareTo(ComponentVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        if (Major != other.Major)
        {
            return Major.CompareTo(other.Major);
        }

        if (Minor != other.Minor)
        {
            return Minor.CompareTo(other.Minor);
        }

        if (Patch != other.Patch)
        {
            return Patch.CompareTo(other.Patch);
        }

        return ComparePrereleases(Prerelease, other.Prerelease);
    }

    /// <summary>
    /// Pre-release ordering per the specification: a release outranks any
    /// pre-release, and identifiers compare numerically when both are
    /// numeric, lexically otherwise, field by field; more fields rank
    /// higher when the common prefix is equal.
    /// </summary>
    private static int ComparePrereleases(string? left, string? right)
    {
        if (left is null && right is null)
        {
            return 0;
        }

        if (left is null)
        {
            return 1;
        }

        if (right is null)
        {
            return -1;
        }

        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        var common = Math.Min(leftParts.Length, rightParts.Length);

        for (var i = 0; i < common; i++)
        {
            var leftNumeric = leftParts[i].All(char.IsAsciiDigit);
            var rightNumeric = rightParts[i].All(char.IsAsciiDigit);

            if (leftNumeric && rightNumeric)
            {
                var comparison = CompareNumeric(leftParts[i], rightParts[i]);
                if (comparison != 0)
                {
                    return comparison;
                }
            }
            else if (leftNumeric != rightNumeric)
            {
                // Numeric identifiers always rank lower than lexical ones.
                return leftNumeric ? -1 : 1;
            }
            else
            {
                var comparison = string.CompareOrdinal(leftParts[i], rightParts[i]);
                if (comparison != 0)
                {
                    return comparison;
                }
            }
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static int CompareNumeric(string left, string right)
    {
        var leftValue = long.Parse(left, CultureInfo.InvariantCulture);
        var rightValue = long.Parse(right, CultureInfo.InvariantCulture);
        return leftValue.CompareTo(rightValue);
    }

    private static bool TryParseNumber(string text, out int value)
    {
        // SemVer forbids leading zeros in the numeric fields.
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
            && value >= 0
            && (text == "0" || !text.StartsWith('0'));
    }

    private static bool IsValidIdentifier(char c)
    {
        return c is >= '0' and <= '9' or >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '-';
    }

    /// <inheritdoc />
    public override string ToString()
    {
        var text = $"{Major}.{Minor}.{Patch}";
        return Prerelease is null ? text : $"{text}-{Prerelease}";
    }
}
