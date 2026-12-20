using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// An entry in the project world bible. Locations, factions, items, quests
/// and mechanics share one shape and are distinguished by
/// <see cref="WorldEntryKind"/>.
/// </summary>
public sealed class WorldEntry : AggregateRoot, IAuditableEntity, ISoftDeletable
{
    private const int NameMaxLength = 100;
    private const int SummaryMaxLength = 1000;

    // Parameterless constructor for object materialization; domain code must
    // always create world entries through Create.
    private WorldEntry()
    {
    }

    /// <summary>Gets the identifier of the owning project.</summary>
    public Guid ProjectId { get; private set; }

    /// <summary>Gets the kind of the entry.</summary>
    public WorldEntryKind Kind { get; private set; }

    /// <summary>Gets the display name of the entry.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the unique, kebab-case slug of the entry.</summary>
    public string Slug { get; private set; } = string.Empty;

    /// <summary>Gets the short summary of the entry; may be empty.</summary>
    public string Summary { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time at which the entry was created.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Gets the user who created the entry.</summary>
    public string CreatedBy { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time of the last modification.</summary>
    public DateTimeOffset ModifiedUtc { get; private set; }

    /// <summary>Gets the user who performed the last modification.</summary>
    public string ModifiedBy { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the entry is archived.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>Gets the UTC time at which the entry was archived, if any.</summary>
    public DateTimeOffset? DeletedUtc { get; private set; }

    /// <summary>
    /// Creates a new world bible entry.
    /// </summary>
    /// <param name="projectId">The owning project; must not be empty.</param>
    /// <param name="kind">The kind of the entry.</param>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="slug">The kebab-case slug; must be a valid slug.</param>
    /// <param name="summary">The short summary; at most 1000 characters, may be empty.</param>
    /// <param name="createdBy">The creating user; required.</param>
    /// <param name="utcNow">The creation time in UTC.</param>
    /// <returns>The created world entry.</returns>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public static WorldEntry Create(
        Guid projectId,
        WorldEntryKind kind,
        string name,
        string slug,
        string summary,
        string createdBy,
        DateTimeOffset utcNow)
    {
        Guid guardedProjectId = Guard.AgainstEmpty(projectId, nameof(projectId));

        string guardedName = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(name, nameof(name)),
            NameMaxLength,
            nameof(name));

        string guardedSlug = EnsureValidSlug(slug);

        string safeSummary = Guard.EnforceMaxLength(
            summary ?? string.Empty,
            SummaryMaxLength,
            nameof(summary));

        string guardedCreatedBy = Guard.AgainstNullOrWhiteSpace(createdBy, nameof(createdBy));

        return new WorldEntry
        {
            ProjectId = guardedProjectId,
            Kind = kind,
            Name = guardedName,
            Slug = guardedSlug,
            Summary = safeSummary,
            CreatedUtc = utcNow,
            CreatedBy = guardedCreatedBy,
            ModifiedUtc = utcNow,
            ModifiedBy = guardedCreatedBy
        };
    }

    /// <summary>
    /// Updates the details of the entry.
    /// </summary>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="summary">The short summary; at most 1000 characters, may be empty.</param>
    /// <param name="modifiedBy">The modifying user; required.</param>
    /// <param name="utcNow">The modification time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void UpdateDetails(string name, string summary, string modifiedBy, DateTimeOffset utcNow)
    {
        string guardedName = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(name, nameof(name)),
            NameMaxLength,
            nameof(name));

        string safeSummary = Guard.EnforceMaxLength(
            summary ?? string.Empty,
            SummaryMaxLength,
            nameof(summary));

        string guardedModifiedBy = Guard.AgainstNullOrWhiteSpace(modifiedBy, nameof(modifiedBy));

        Name = guardedName;
        Summary = safeSummary;
        ModifiedBy = guardedModifiedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Archives the entry. Archiving is soft: the record stays available for
    /// restore.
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
    /// Restores an archived entry.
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

    private static string EnsureValidSlug(string? slug)
    {
        string guardedSlug = Guard.AgainstNullOrWhiteSpace(slug, nameof(slug));

        // The Slug property shadows the Slug helper class; the call is fully
        // qualified on purpose.
        if (!GameStudio.SharedKernel.Slug.IsValid(guardedSlug))
        {
            throw new DomainException(
                $"The slug '{guardedSlug}' is not valid. A slug must be kebab-case, for example 'ironkeep'.");
        }

        return guardedSlug;
    }
}
