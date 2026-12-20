using GameStudio.SharedKernel;

namespace GameStudio.Infrastructure;

/// <summary>
/// The production clock; returns the real system time in UTC.
/// </summary>
public sealed class SystemClock : IClock
{
    /// <summary>Gets the current UTC time of the machine.</summary>
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
