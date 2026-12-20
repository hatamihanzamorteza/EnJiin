namespace GameStudio.SharedKernel;

/// <summary>
/// Marks a type as a domain event raised by an entity when meaningful state
/// changes occur inside the domain.
/// </summary>
public interface IDomainEvent
{
    /// <summary>Gets the UTC timestamp at which the event occurred.</summary>
    DateTimeOffset OccurredOnUtc { get; }
}
