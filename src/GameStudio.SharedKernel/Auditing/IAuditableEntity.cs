namespace GameStudio.SharedKernel;

/// <summary>
/// Exposes audit state for entities whose creation and modification must be
/// attributable to an acting user.
/// </summary>
public interface IAuditableEntity
{
    /// <summary>Gets the UTC time at which the entity was created.</summary>
    DateTimeOffset CreatedUtc { get; }

    /// <summary>Gets the user who created the entity.</summary>
    string CreatedBy { get; }

    /// <summary>Gets the UTC time of the last modification.</summary>
    DateTimeOffset ModifiedUtc { get; }

    /// <summary>Gets the user who performed the last modification.</summary>
    string ModifiedBy { get; }
}
