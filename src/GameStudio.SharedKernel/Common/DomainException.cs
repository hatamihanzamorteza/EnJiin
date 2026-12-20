namespace GameStudio.SharedKernel;

/// <summary>
/// Thrown when a domain invariant is violated. Expected validation failures
/// in use cases surface as <see cref="Result"/> failures instead; this
/// exception is reserved for state that must never exist.
/// </summary>
public class DomainException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DomainException"/> class
    /// with the specified message.
    /// </summary>
    /// <param name="message">The message describing the invariant violation.</param>
    public DomainException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DomainException"/> class
    /// with the specified message and inner exception.
    /// </summary>
    /// <param name="message">The message describing the invariant violation.</param>
    /// <param name="innerException">The exception that caused this violation.</param>
    public DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
