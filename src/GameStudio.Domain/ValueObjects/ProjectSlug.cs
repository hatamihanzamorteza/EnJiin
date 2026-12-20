using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// The unique, kebab-case identifier of a game project. Doubles as the folder
/// name of the generated workspace. Immutable value object; equality is based
/// solely on the slug text.
/// </summary>
public sealed class ProjectSlug
{
    private ProjectSlug(string value)
    {
        Value = value;
    }

    /// <summary>Gets the kebab-case slug text.</summary>
    public string Value { get; }

    /// <summary>
    /// Creates a slug from an already formatted value.
    /// </summary>
    /// <param name="value">The kebab-case value, for example "my-game".</param>
    /// <returns>The project slug.</returns>
    /// <exception cref="DomainException">The value is not a valid slug.</exception>
    public static ProjectSlug Create(string value)
    {
        if (!Slug.IsValid(value))
        {
            throw new DomainException(
                $"The slug '{value ?? string.Empty}' is not valid. A slug must be kebab-case, for example 'my-game'.");
        }

        return new ProjectSlug(value);
    }

    /// <summary>
    /// Generates a slug from a display name.
    /// </summary>
    /// <param name="name">The name to derive the slug from.</param>
    /// <returns>The generated project slug.</returns>
    /// <exception cref="DomainException">No valid slug could be generated from the name.</exception>
    public static ProjectSlug FromName(string name)
    {
        return new ProjectSlug(Slug.Generate(name));
    }

    /// <summary>Returns the slug text.</summary>
    /// <returns>The slug text.</returns>
    public override string ToString()
    {
        return Value;
    }

    /// <summary>
    /// Determines whether the specified object is a slug with the same text.
    /// </summary>
    /// <param name="obj">The object to compare against.</param>
    /// <returns>True when both slugs carry the same text.</returns>
    public override bool Equals(object? obj)
    {
        return obj is ProjectSlug other
            && string.Equals(Value, other.Value, StringComparison.Ordinal);
    }

    /// <summary>Returns the case-sensitive hash code of the slug text.</summary>
    /// <returns>The hash code of the slug text.</returns>
    public override int GetHashCode()
    {
        return StringComparer.Ordinal.GetHashCode(Value);
    }

    /// <summary>
    /// Compares two slugs for equality; null equals null.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>True when both operands carry the same slug text.</returns>
    public static bool operator ==(ProjectSlug? left, ProjectSlug? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>
    /// Compares two slugs for inequality.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>True when the operands carry different slug text.</returns>
    public static bool operator !=(ProjectSlug? left, ProjectSlug? right)
    {
        return !(left == right);
    }
}
