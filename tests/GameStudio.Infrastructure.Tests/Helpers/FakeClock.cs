using GameStudio.SharedKernel;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Clock implementation with a fixed, settable UTC time.
/// </summary>
internal sealed class FakeClock : IClock
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FakeClock"/> class.
    /// </summary>
    /// <param name="utcNow">The fixed UTC time to return.</param>
    public FakeClock(DateTimeOffset utcNow)
    {
        UtcNow = utcNow;
    }

    /// <summary>Gets or sets the UTC time returned by the clock.</summary>
    public DateTimeOffset UtcNow { get; set; }
}
