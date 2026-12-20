namespace GameStudio.SharedKernel;

/// <summary>
/// The outcome of an operation that produces no value. A success carries no
/// errors; a failure carries one or more <see cref="Error"/> entries.
/// </summary>
public sealed class Result
{
    private const string FailureRequiresError = "At least one error is required to construct a failure result.";

    private readonly Error[] _errors;

    private Result(Error[] errors)
    {
        _errors = errors;
    }

    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => _errors.Length == 0;

    /// <summary>Gets a value indicating whether the operation failed.</summary>
    public bool IsFailure => _errors.Length > 0;

    /// <summary>Gets the errors of a failure; always empty for a success.</summary>
    public IReadOnlyList<Error> Errors => _errors;

    /// <summary>
    /// Creates a successful result without errors.
    /// </summary>
    /// <returns>A successful result.</returns>
    public static Result Success()
    {
        return new Result([]);
    }

    /// <summary>
    /// Creates a failed result carrying a single error.
    /// </summary>
    /// <param name="error">The error; must not be null.</param>
    /// <returns>A failed result.</returns>
    public static Result Failure(Error error)
    {
        if (error is null)
        {
            throw new ArgumentException(FailureRequiresError, nameof(error));
        }

        return new Result([error]);
    }

    /// <summary>
    /// Creates a failed result carrying one or more errors.
    /// </summary>
    /// <param name="errors">The errors; at least one is required.</param>
    /// <returns>A failed result.</returns>
    public static Result Failure(params Error[] errors)
    {
        if (errors is null || errors.Length == 0)
        {
            throw new ArgumentException(FailureRequiresError, nameof(errors));
        }

        return new Result([.. errors]);
    }

    /// <summary>
    /// Creates a failed result from a collection of errors.
    /// </summary>
    /// <param name="errors">The errors; at least one is required.</param>
    /// <returns>A failed result.</returns>
    public static Result Failure(IEnumerable<Error> errors)
    {
        if (errors is null)
        {
            throw new ArgumentException(FailureRequiresError, nameof(errors));
        }

        Error[] materialized = [.. errors];

        if (materialized.Length == 0)
        {
            throw new ArgumentException(FailureRequiresError, nameof(errors));
        }

        return new Result(materialized);
    }
}

/// <summary>
/// The outcome of an operation that produces a value. A success exposes the
/// value through <see cref="Value"/>; a failure carries errors instead.
/// </summary>
/// <typeparam name="T">The type of the produced value.</typeparam>
public sealed class Result<T>
{
    private const string FailureRequiresError = "At least one error is required to construct a failure result.";

    private readonly T _value;
    private readonly Error[] _errors;

    private Result(T value, Error[] errors)
    {
        _value = value;
        _errors = errors;
    }

    /// <summary>Gets a value indicating whether the operation succeeded.</summary>
    public bool IsSuccess => _errors.Length == 0;

    /// <summary>Gets a value indicating whether the operation failed.</summary>
    public bool IsFailure => _errors.Length > 0;

    /// <summary>Gets the errors of a failure; always empty for a success.</summary>
    public IReadOnlyList<Error> Errors => _errors;

    /// <summary>
    /// Gets the produced value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The result is a failure.</exception>
    public T Value
    {
        get
        {
            if (IsFailure)
            {
                throw new InvalidOperationException("The value of a failed result cannot be accessed.");
            }

            return _value;
        }
    }

    /// <summary>
    /// Creates a successful result carrying the produced value.
    /// </summary>
    /// <param name="value">The produced value.</param>
    /// <returns>A successful result.</returns>
    public static Result<T> Success(T value)
    {
        return new Result<T>(value, []);
    }

    /// <summary>
    /// Creates a failed result carrying a single error.
    /// </summary>
    /// <param name="error">The error; must not be null.</param>
    /// <returns>A failed result.</returns>
    public static Result<T> Failure(Error error)
    {
        if (error is null)
        {
            throw new ArgumentException(FailureRequiresError, nameof(error));
        }

        return new Result<T>(default!, [error]);
    }

    /// <summary>
    /// Creates a failed result carrying one or more errors.
    /// </summary>
    /// <param name="errors">The errors; at least one is required.</param>
    /// <returns>A failed result.</returns>
    public static Result<T> Failure(params Error[] errors)
    {
        if (errors is null || errors.Length == 0)
        {
            throw new ArgumentException(FailureRequiresError, nameof(errors));
        }

        return new Result<T>(default!, [.. errors]);
    }
}
