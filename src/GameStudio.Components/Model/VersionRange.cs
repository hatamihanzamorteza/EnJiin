using System.Globalization;

namespace GameStudio.Components.Model;

/// <summary>
/// A version constraint for a required component: an exact version, or an
/// inclusive minimum combined with an exclusive maximum. Written either as
/// a single version (<c>17.5.0</c>, meaning exactly that version) or as a
/// range (<c>&gt;=16.4 &lt;18</c>, meaning 16.4 or newer but below 18).
/// </summary>
public sealed record VersionRange
{
    /// <summary>Gets the exact version, when the requirement pins one version.</summary>
    public ComponentVersion? Exact { get; }

    /// <summary>Gets the inclusive minimum version of a range.</summary>
    public ComponentVersion? Minimum { get; }

    /// <summary>Gets the exclusive maximum version of a range.</summary>
    public ComponentVersion? Maximum { get; }

    private VersionRange(ComponentVersion? exact, ComponentVersion? minimum, ComponentVersion? maximum)
    {
        Exact = exact;
        Minimum = minimum;
        Maximum = maximum;
    }

    /// <summary>
    /// Creates a range from a minimum (inclusive) and a maximum (exclusive).
    /// </summary>
    /// <param name="minimum">The minimum version; null means no lower bound.</param>
    /// <param name="maximum">The maximum version; null means no upper bound.</param>
    /// <returns>The version range.</returns>
    public static VersionRange Between(ComponentVersion? minimum, ComponentVersion? maximum)
    {
        return new VersionRange(null, minimum, maximum);
    }

    /// <summary>
    /// Parses a version requirement string.
    /// </summary>
    /// <param name="text">An exact version or a <c>&gt;=min &lt;max</c> range.</param>
    /// <returns>The parsed range.</returns>
    /// <exception cref="ArgumentException">The string is malformed.</exception>
    public static VersionRange Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("A version range cannot be empty.", nameof(text));
        }

        var parts = text!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        ComponentVersion? exact = null;
        ComponentVersion? minimum = null;
        ComponentVersion? maximum = null;

        foreach (var part in parts)
        {
            if (part.StartsWith(">=", StringComparison.Ordinal))
            {
                if (minimum is not null || exact is not null)
                {
                    throw new ArgumentException($"'{text}' is not a valid version range.", nameof(text));
                }

                minimum = ParseBound(part[2..], isMinimum: true, text);
            }
            else if (part.StartsWith("<=", StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"'{text}': '<=' bounds are not supported; write ranges as >=min <max.", nameof(text));
            }
            else if (part.StartsWith('<'))
            {
                if (maximum is not null || exact is not null)
                {
                    throw new ArgumentException($"'{text}' is not a valid version range.", nameof(text));
                }

                maximum = ParseBound(part[1..], isMinimum: false, text);
            }
            else if (part.StartsWith('>') || part.StartsWith('^') || part.StartsWith('~'))
            {
                throw new ArgumentException(
                    $"'{text}': only '>=minimum <maximum' ranges and exact versions are supported.", nameof(text));
            }
            else
            {
                if (exact is not null || minimum is not null || maximum is not null)
                {
                    throw new ArgumentException($"'{text}' is not a valid version range.", nameof(text));
                }

                if (!ComponentVersion.TryParse(part, out var version))
                {
                    throw new ArgumentException($"'{text}' is not a valid version range.", nameof(text));
                }

                exact = version;
            }
        }

        if (exact is not null)
        {
            return new VersionRange(exact, null, null);
        }

        if (minimum is null && maximum is null)
        {
            throw new ArgumentException($"'{text}' is not a valid version range.", nameof(text));
        }

        return new VersionRange(null, minimum, maximum);
    }

    /// <summary>
    /// Parses one bound. Partial versions are zero-padded
    /// (<c>16.4</c> becomes <c>16.4.0</c>). An upper bound without a
    /// pre-release is tightened to exclude the pre-releases of the bound
    /// itself: <c>&lt;18</c> must mean "no 18 at all", not "17.9 plus the
    /// release candidates of 18".
    /// </summary>
    private static ComponentVersion ParseBound(string text, bool isMinimum, string fullRange)
    {
        if (ComponentVersion.TryParse(text, out var version))
        {
            return TightenUpperBound(version, isMinimum);
        }

        if (!TryParsePadded(text, out version))
        {
            throw new ArgumentException($"'{fullRange}' is not a valid version range.", nameof(fullRange));
        }

        return TightenUpperBound(version, isMinimum);
    }

    private static ComponentVersion TightenUpperBound(ComponentVersion version, bool isMinimum)
    {
        if (isMinimum || version.Prerelease is not null)
        {
            return version;
        }

        return new ComponentVersion(version.Major, version.Minor, version.Patch, "0");
    }

    /// <summary>
    /// Parses a partial version by zero-padding the missing fields.
    /// </summary>
    private static bool TryParsePadded(string text, out ComponentVersion version)
    {
        version = new ComponentVersion(0, 0, 0, null);

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('.');
        if (parts.Length is < 1 or > 3)
        {
            return false;
        }

        var numbers = new List<int>(3);
        foreach (var part in parts)
        {
            if (!int.TryParse(part, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var number)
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

    /// <summary>
    /// Checks whether a version satisfies this range.
    /// </summary>
    /// <param name="version">The candidate version.</param>
    /// <returns>True when the version is inside the range.</returns>
    public bool IsSatisfiedBy(ComponentVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);

        if (Exact is not null)
        {
            return version.CompareTo(Exact) == 0;
        }

        if (Minimum is not null && version.CompareTo(Minimum) < 0)
        {
            return false;
        }

        if (Maximum is not null && version.CompareTo(Maximum) >= 0)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Intersects this range with another. Used when a caller must further
    /// restrict an accepted range - for example binding a stateful
    /// component to the major version of the data directory it owns.
    /// </summary>
    /// <param name="other">The range to intersect with.</param>
    /// <returns>The intersection, or null when the two ranges share no version.</returns>
    public VersionRange? IntersectWith(VersionRange other)
    {
        ArgumentNullException.ThrowIfNull(other);

        if (Exact is not null)
        {
            return other.IsSatisfiedBy(Exact) ? this : null;
        }

        if (other.Exact is not null)
        {
            return IsSatisfiedBy(other.Exact) ? other : null;
        }

        var minimum = MaximumOf(Minimum, other.Minimum);
        var maximum = MinimumOf(Maximum, other.Maximum);
        return minimum is not null && maximum is not null && minimum.CompareTo(maximum) >= 0
            ? null
            : new VersionRange(null, minimum, maximum);
    }

    /// <summary>
    /// The range covering exactly one major version
    /// (<c>&gt;=major.0.0 &lt;major+1.0.0</c>), the building block for
    /// pinning a stateful component to the major its data belongs to.
    /// </summary>
    /// <param name="major">The major version to cover.</param>
    /// <returns>The range covering that major only.</returns>
    public static VersionRange ForMajor(int major)
    {
        return new VersionRange(
            null,
            new ComponentVersion(major, 0, 0, null),
            new ComponentVersion(major + 1, 0, 0, "0"));
    }

    private static ComponentVersion? MaximumOf(ComponentVersion? left, ComponentVersion? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        return left.CompareTo(right) >= 0 ? left : right;
    }

    private static ComponentVersion? MinimumOf(ComponentVersion? left, ComponentVersion? right)
    {
        if (left is null)
        {
            return right;
        }

        if (right is null)
        {
            return left;
        }

        return left.CompareTo(right) <= 0 ? left : right;
    }

    /// <summary>
    /// Selects the best version from a set of candidates: the highest
    /// version that satisfies the range, preferring releases over
    /// pre-releases at the same version triple.
    /// </summary>
    /// <param name="candidates">The available versions.</param>
    /// <returns>The best matching version, or null when none match.</returns>
    public ComponentVersion? SelectBest(IEnumerable<ComponentVersion> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        return candidates
            .Where(IsSatisfiedBy)
            .OrderByDescending(version => version)
            .FirstOrDefault();
    }

    /// <inheritdoc />
    public override string ToString()
    {
        if (Exact is not null)
        {
            return Exact.ToString()!;
        }

        var parts = new List<string>(2);
        if (Minimum is not null)
        {
            parts.Add($">={Minimum}");
        }

        if (Maximum is not null)
        {
            parts.Add($"<{Maximum}");
        }

        return parts.Count == 0 ? "any" : string.Join(' ', parts);
    }
}
