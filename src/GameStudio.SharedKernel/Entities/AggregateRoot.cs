namespace GameStudio.SharedKernel;

/// <summary>
/// Base type for aggregate roots. Aggregates are the only consistency
/// boundaries in the domain; everything inside is guarded by the aggregate.
/// </summary>
public abstract class AggregateRoot : Entity
{
    /// <summary>
    /// Initializes a new aggregate with a freshly generated identifier.
    /// </summary>
    protected AggregateRoot()
    {
    }

    /// <summary>
    /// Initializes a new aggregate with an existing identifier.
    /// </summary>
    /// <param name="id">The aggregate identifier; must not be empty.</param>
    protected AggregateRoot(Guid id)
        : base(id)
    {
    }
}
