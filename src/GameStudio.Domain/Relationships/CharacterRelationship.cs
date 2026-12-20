using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// A directional relationship between two characters of the same project.
/// Carries how the source character relates to the target character.
/// </summary>
/// <remarks>
/// <para>
/// Relationships are strictly directional. An instance describes only how
/// the source character views and relates to the target character. The
/// reverse perspective is a separate, independent relationship entity
/// (from the target back to the source) with its own type, sentiment and
/// perspective text; it is never implied or mirrored by this instance.
/// </para>
/// <para>
/// The source and target characters must be different characters.
/// </para>
/// </remarks>
public sealed class CharacterRelationship : AggregateRoot, IAuditableEntity, ISoftDeletable
{
    private const int PerspectiveMaxLength = 2000;

    // Parameterless constructor for object materialization; domain code must
    // always create relationships through Create.
    private CharacterRelationship()
    {
    }

    /// <summary>Gets the identifier of the owning project.</summary>
    public Guid ProjectId { get; private set; }

    /// <summary>Gets the identifier of the character whose perspective this relationship describes.</summary>
    public Guid SourceCharacterId { get; private set; }

    /// <summary>Gets the identifier of the character being related to.</summary>
    public Guid TargetCharacterId { get; private set; }

    /// <summary>Gets the nature of the bond from the source to the target.</summary>
    public RelationshipType Type { get; private set; }

    /// <summary>Gets the emotional tone from the source towards the target.</summary>
    public RelationshipSentiment Sentiment { get; private set; }

    /// <summary>Gets how the source character sees the target character; required, at most 2000 characters.</summary>
    public string SourcePerspective { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time at which the relationship was created.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Gets the user who created the relationship.</summary>
    public string CreatedBy { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time of the last modification.</summary>
    public DateTimeOffset ModifiedUtc { get; private set; }

    /// <summary>Gets the user who performed the last modification.</summary>
    public string ModifiedBy { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the relationship is archived.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>Gets the UTC time at which the relationship was archived, if any.</summary>
    public DateTimeOffset? DeletedUtc { get; private set; }

    /// <summary>
    /// Creates a new directional relationship between two distinct
    /// characters.
    /// </summary>
    /// <param name="projectId">The owning project; must not be empty.</param>
    /// <param name="sourceCharacterId">The character whose perspective is described; must not be empty.</param>
    /// <param name="targetCharacterId">The character being related to; must not be empty and must differ from the source.</param>
    /// <param name="type">The nature of the bond.</param>
    /// <param name="sentiment">The emotional tone of the bond.</param>
    /// <param name="sourcePerspective">How the source character sees the target; required, at most 2000 characters.</param>
    /// <param name="createdBy">The creating user; required.</param>
    /// <param name="utcNow">The creation time in UTC.</param>
    /// <returns>The created relationship.</returns>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public static CharacterRelationship Create(
        Guid projectId,
        Guid sourceCharacterId,
        Guid targetCharacterId,
        RelationshipType type,
        RelationshipSentiment sentiment,
        string sourcePerspective,
        string createdBy,
        DateTimeOffset utcNow)
    {
        Guid guardedProjectId = Guard.AgainstEmpty(projectId, nameof(projectId));

        Guid guardedSourceCharacterId = Guard.AgainstEmpty(sourceCharacterId, nameof(sourceCharacterId));

        Guid guardedTargetCharacterId = Guard.AgainstEmpty(targetCharacterId, nameof(targetCharacterId));

        if (guardedSourceCharacterId == guardedTargetCharacterId)
        {
            throw new DomainException("A character cannot have a relationship with itself.");
        }

        string guardedPerspective = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(sourcePerspective, nameof(sourcePerspective)),
            PerspectiveMaxLength,
            nameof(sourcePerspective));

        string guardedCreatedBy = Guard.AgainstNullOrWhiteSpace(createdBy, nameof(createdBy));

        return new CharacterRelationship
        {
            ProjectId = guardedProjectId,
            SourceCharacterId = guardedSourceCharacterId,
            TargetCharacterId = guardedTargetCharacterId,
            Type = type,
            Sentiment = sentiment,
            SourcePerspective = guardedPerspective,
            CreatedUtc = utcNow,
            CreatedBy = guardedCreatedBy,
            ModifiedUtc = utcNow,
            ModifiedBy = guardedCreatedBy
        };
    }

    /// <summary>
    /// Updates how the source character relates to the target character.
    /// </summary>
    /// <param name="type">The nature of the bond.</param>
    /// <param name="sentiment">The emotional tone of the bond.</param>
    /// <param name="sourcePerspective">How the source character sees the target; required, at most 2000 characters.</param>
    /// <param name="modifiedBy">The modifying user; required.</param>
    /// <param name="utcNow">The modification time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void UpdatePerspective(
        RelationshipType type,
        RelationshipSentiment sentiment,
        string sourcePerspective,
        string modifiedBy,
        DateTimeOffset utcNow)
    {
        string guardedPerspective = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(sourcePerspective, nameof(sourcePerspective)),
            PerspectiveMaxLength,
            nameof(sourcePerspective));

        string guardedModifiedBy = Guard.AgainstNullOrWhiteSpace(modifiedBy, nameof(modifiedBy));

        Type = type;
        Sentiment = sentiment;
        SourcePerspective = guardedPerspective;
        ModifiedBy = guardedModifiedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Archives the relationship. Archiving is soft: the record stays
    /// available for restore.
    /// </summary>
    /// <param name="archivedBy">The archiving user; required.</param>
    /// <param name="utcNow">The archive time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void Archive(string archivedBy, DateTimeOffset utcNow)
    {
        string guardedArchivedBy = Guard.AgainstNullOrWhiteSpace(archivedBy, nameof(archivedBy));

        IsDeleted = true;
        DeletedUtc = utcNow;
        ModifiedBy = guardedArchivedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Restores an archived relationship.
    /// </summary>
    /// <param name="restoredBy">The restoring user; required.</param>
    /// <param name="utcNow">The restore time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void Restore(string restoredBy, DateTimeOffset utcNow)
    {
        string guardedRestoredBy = Guard.AgainstNullOrWhiteSpace(restoredBy, nameof(restoredBy));

        IsDeleted = false;
        DeletedUtc = null;
        ModifiedBy = guardedRestoredBy;
        ModifiedUtc = utcNow;
    }
}
