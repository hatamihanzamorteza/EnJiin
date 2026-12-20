namespace GameStudio.SharedKernel;

/// <summary>
/// Guard clauses that enforce domain preconditions. Every check throws a
/// <see cref="DomainException"/> on violation and returns the validated value
/// so guards can be applied inline.
/// </summary>
public static class Guard
{
    /// <summary>
    /// Validates that a string is not null, empty or whitespace only.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>The validated string.</returns>
    public static string AgainstNullOrWhiteSpace(string? value, string paramName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new DomainException($"{paramName} is required.");
        }

        return value;
    }

    /// <summary>
    /// Validates that a string does not exceed the maximum length. Optional
    /// text must be normalized to an empty string before this check.
    /// </summary>
    /// <param name="value">The value to validate; must not be null.</param>
    /// <param name="maxLength">The inclusive maximum number of characters.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>The validated string.</returns>
    public static string EnforceMaxLength(string value, int maxLength, string paramName)
    {
        ArgumentNullException.ThrowIfNull(value);

        if (value.Length > maxLength)
        {
            throw new DomainException($"{paramName} must not exceed {maxLength} characters.");
        }

        return value;
    }

    /// <summary>
    /// Validates that an object reference is not null.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>The validated object.</returns>
    public static object AgainstNull(object? value, string paramName)
    {
        if (value is null)
        {
            throw new DomainException($"{paramName} is required.");
        }

        return value;
    }

    /// <summary>
    /// Validates that a <see cref="Guid"/> is not empty.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>The validated identifier.</returns>
    public static Guid AgainstEmpty(Guid value, string paramName)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException($"{paramName} cannot be empty.");
        }

        return value;
    }

    /// <summary>
    /// Validates that an integer is not negative.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>The validated integer.</returns>
    public static int AgainstNegative(int value, string paramName)
    {
        if (value < 0)
        {
            throw new DomainException($"{paramName} cannot be negative.");
        }

        return value;
    }

    /// <summary>
    /// Validates that an integer lies within the inclusive range.
    /// </summary>
    /// <param name="value">The value to validate.</param>
    /// <param name="min">The inclusive lower bound.</param>
    /// <param name="max">The inclusive upper bound.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>The validated integer.</returns>
    public static int AgainstOutOfRange(int value, int min, int max, string paramName)
    {
        if (value < min || value > max)
        {
            throw new DomainException($"{paramName} must be between {min} and {max}.");
        }

        return value;
    }

    /// <summary>
    /// Validates that a collection is not null and contains at least one
    /// entry. The input is materialized into a read-only copy so later
    /// mutation by the caller cannot affect the validated result.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="value">The collection to validate.</param>
    /// <param name="paramName">The name of the parameter being validated.</param>
    /// <returns>A read-only collection containing the validated entries.</returns>
    public static IReadOnlyCollection<T> AgainstEmpty<T>(IEnumerable<T>? value, string paramName)
    {
        List<T> materialized = value is null ? [] : [.. value];

        if (materialized.Count == 0)
        {
            throw new DomainException($"{paramName} must contain at least one entry.");
        }

        return materialized.AsReadOnly();
    }
}
