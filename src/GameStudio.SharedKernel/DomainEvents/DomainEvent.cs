namespace GameStudio.SharedKernel;

/// <summary>
/// Base class for domain events. Stamps every event with the UTC time of
/// occurrence at the moment of construction.
/// </summary>
public abstract class DomainEvent : IDomainEvent
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DomainEvent"/> class and
    /// records the current UTC time.
    /// </summary>
    protected DomainEvent()
    {
        OccurredOnUtc = DateTimeOffset.UtcNow;
    }

    /// <summary>Gets the UTC timestamp at which the event occurred.</summary>
    public DateTimeOffset OccurredOnUtc { get; }
}
