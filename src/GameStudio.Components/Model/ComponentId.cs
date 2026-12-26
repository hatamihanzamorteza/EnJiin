namespace GameStudio.Components.Model;

/// <summary>
/// The stable identifier of a component, for example
/// <c>postgresql</c> or <c>dotnet-runtime</c>. Lower-case letters, digits
/// and hyphens only, so the identifier is safe as a directory name, a
/// JSON key and a lock name without further escaping. Construct through
/// <see cref="Parse"/>; the manifest and catalog loaders reject anything
/// else.
/// </summary>
/// <param name="Value">The identifier string.</param>
public readonly record struct ComponentId(string Value)
{
    /// <summary>
    /// Parses and validates a component identifier.
    /// </summary>
    /// <param name="value">The identifier string.</param>
    /// <returns>The component identifier.</returns>
    /// <exception cref="ArgumentException">The identifier is malformed.</exception>
    public static ComponentId Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value!.Length > 64)
        {
            throw new ArgumentException($"'{value}' is not a valid component id.", nameof(value));
        }

        var valid = value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
        if (!valid || value.StartsWith('-') || value.EndsWith('-') || value.Contains("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{value}' is not a valid component id.", nameof(value));
        }

        return new ComponentId(value);
    }

    /// <summary>
    /// Attempts to parse a component identifier without throwing.
    /// </summary>
    /// <param name="value">The identifier string.</param>
    /// <param name="id">The parsed identifier; only meaningful when true is returned.</param>
    /// <returns>True when the identifier is valid.</returns>
    public static bool TryParse(string? value, out ComponentId id)
    {
        try
        {
            id = Parse(value);
            return true;
        }
        catch (ArgumentException)
        {
            id = default;
            return false;
        }
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Value ?? string.Empty;
    }
}
