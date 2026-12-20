namespace GameStudio.SharedKernel;

/// <summary>
/// Abstracts the system clock so that time-dependent logic stays testable
/// and deterministic under test.
/// </summary>
public interface IClock
{
    /// <summary>Gets the current UTC time.</summary>
    DateTimeOffset UtcNow { get; }
}
