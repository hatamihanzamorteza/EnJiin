namespace GameStudio.SharedKernel;

/// <summary>
/// Exposes soft-delete state for entities that are archived instead of being
/// physically removed.
/// </summary>
public interface ISoftDeletable
{
    /// <summary>Gets a value indicating whether the entity is archived.</summary>
    bool IsDeleted { get; }

    /// <summary>Gets the UTC time at which the entity was archived, if any.</summary>
    DateTimeOffset? DeletedUtc { get; }
}
