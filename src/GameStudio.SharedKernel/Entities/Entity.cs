namespace GameStudio.SharedKernel;

/// <summary>
/// Base type for all entities. Provides identity, identity-based equality
/// and management of the domain events raised by the instance.
/// </summary>
public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>
    /// Initializes a new transient entity with a freshly generated identifier.
    /// </summary>
    protected Entity()
        : this(Guid.NewGuid())
    {
    }

    /// <summary>
    /// Initializes a new entity with an existing identifier.
    /// </summary>
    /// <param name="id">The entity identifier; must not be empty.</param>
    protected Entity(Guid id)
    {
        Id = Guard.AgainstEmpty(id, nameof(id));
    }

    /// <summary>Gets the unique identifier of the entity.</summary>
    public Guid Id { get; protected set; }

    /// <summary>
    /// Gets the domain events raised since the last call to
    /// <see cref="ClearDomainEvents"/>. Dispatch and clear them after
    /// persisting the entity.
    /// </summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    /// <summary>
    /// Raises a domain event and queues it for later dispatch.
    /// </summary>
    /// <param name="domainEvent">The event to raise; null is ignored.</param>
    protected void RaiseDomainEvent(IDomainEvent domainEvent)
    {
        if (domainEvent is null)
        {
            return;
        }

        _domainEvents.Add(domainEvent);
    }

    /// <summary>
    /// Removes all queued domain events.
    /// </summary>
    public void ClearDomainEvents()
    {
        _domainEvents.Clear();
    }

    /// <summary>
    /// Determines whether the specified object is the same entity: either the
    /// same instance, or an instance of the same runtime type carrying the
    /// same identifier.
    /// </summary>
    /// <param name="obj">The object to compare against.</param>
    /// <returns>True when both sides represent the same entity.</returns>
    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(this, obj))
        {
            return true;
        }

        if (obj is not Entity other)
        {
            return false;
        }

        if (GetType() != other.GetType())
        {
            return false;
        }

        return Id == other.Id;
    }

    /// <summary>Returns the hash code of the entity identifier.</summary>
    /// <returns>The hash code of <see cref="Id"/>.</returns>
    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }

    /// <summary>
    /// Compares two entities for identity equality; null equals null.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>True when both operands represent the same entity.</returns>
    public static bool operator ==(Entity? left, Entity? right)
    {
        if (left is null)
        {
            return right is null;
        }

        return left.Equals(right);
    }

    /// <summary>
    /// Compares two entities for identity inequality.
    /// </summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <returns>True when the operands represent different entities.</returns>
    public static bool operator !=(Entity? left, Entity? right)
    {
        return !(left == right);
    }
}
