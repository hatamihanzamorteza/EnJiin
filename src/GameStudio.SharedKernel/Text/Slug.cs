using System.Text.RegularExpressions;

namespace GameStudio.SharedKernel;

/// <summary>
/// Generates and validates kebab-case slugs for names that become folder
/// names or stable identifiers. A valid slug consists of lowercase ASCII
/// alphanumeric segments joined by single hyphens and is at most 64
/// characters long.
/// </summary>
public static class Slug
{
    private const int MaxLength = 64;

    private static readonly Regex KebabCasePattern = new(
        @"\A[a-z0-9]+(-[a-z0-9]+)*\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex NonAlphanumericRun = new(
        @"[^a-z0-9]+",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Tries to generate a slug from a display name: trims and lowercases the
    /// name, collapses every run of non-alphanumeric characters into a single
    /// hyphen and removes leading and trailing hyphens.
    /// </summary>
    /// <param name="name">The name to convert; may be null.</param>
    /// <param name="slug">The generated slug when the method returns true; otherwise an empty string.</param>
    /// <returns>True when a non-empty slug of at most 64 characters was produced.</returns>
    public static bool TryGenerate(string? name, out string slug)
    {
        slug = string.Empty;

        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        string candidate = NonAlphanumericRun.Replace(name.Trim().ToLowerInvariant(), "-").Trim('-');

        if (candidate.Length is < 1 or > MaxLength)
        {
            return false;
        }

        slug = candidate;
        return true;
    }

    /// <summary>
    /// Generates a slug from a display name, or throws when no valid slug can
    /// be produced.
    /// </summary>
    /// <param name="name">The name to convert; may be null.</param>
    /// <returns>The kebab-case slug.</returns>
    /// <exception cref="DomainException">No valid slug could be generated.</exception>
    public static string Generate(string? name)
    {
        if (!TryGenerate(name, out string slug))
        {
            throw new DomainException(
                $"A valid slug of at most {MaxLength} characters could not be generated from '{name ?? string.Empty}'.");
        }

        return slug;
    }

    /// <summary>
    /// Determines whether a value is a valid slug: lowercase alphanumeric
    /// segments separated by single hyphens, between 1 and 64 characters.
    /// </summary>
    /// <param name="value">The value to check; may be null.</param>
    /// <returns>True when the value is a valid slug.</returns>
    public static bool IsValid(string? value)
    {
        return value is not null
            && value.Length <= MaxLength
            && KebabCasePattern.IsMatch(value);
    }
}
