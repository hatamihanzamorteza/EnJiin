using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// A production asset tracked for a game project, with its category, status,
/// requirements, notes and external references.
/// </summary>
public sealed class GameAsset : AggregateRoot, IAuditableEntity, ISoftDeletable
{
    private const int NameMaxLength = 100;
    private const int DescriptionMaxLength = 4000;
    private const int RequirementsMaxLength = 2000;
    private const int NotesMaxLength = 2000;
    private const int ReferenceCountMax = 20;
    private const int ReferenceLengthMax = 500;

    private readonly List<string> _references = [];

    // Parameterless constructor for object materialization; domain code must
    // always create assets through Create.
    private GameAsset()
    {
    }

    /// <summary>Gets the identifier of the owning project.</summary>
    public Guid ProjectId { get; private set; }

    /// <summary>Gets the production category of the asset.</summary>
    public AssetCategory Category { get; private set; }

    /// <summary>Gets the display name of the asset.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the description of the asset; may be empty.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Gets the lifecycle status of the asset.</summary>
    public AssetStatus Status { get; private set; }

    /// <summary>Gets the production requirements of the asset; may be empty.</summary>
    public string Requirements { get; private set; } = string.Empty;

    /// <summary>Gets the working notes of the asset; may be empty.</summary>
    public string Notes { get; private set; } = string.Empty;

    /// <summary>Gets the external references of the asset; at most 20 entries of 1 to 500 characters each.</summary>
    public IReadOnlyCollection<string> References => _references.AsReadOnly();

    /// <summary>Gets the UTC time at which the asset was created.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Gets the user who created the asset.</summary>
    public string CreatedBy { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time of the last modification.</summary>
    public DateTimeOffset ModifiedUtc { get; private set; }

    /// <summary>Gets the user who performed the last modification.</summary>
    public string ModifiedBy { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the asset is archived.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>Gets the UTC time at which the asset was archived, if any.</summary>
    public DateTimeOffset? DeletedUtc { get; private set; }

    /// <summary>
    /// Creates a new game asset.
    /// </summary>
    /// <param name="projectId">The owning project; must not be empty.</param>
    /// <param name="category">The production category.</param>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="description">The description; at most 4000 characters, may be empty.</param>
    /// <param name="status">The lifecycle status.</param>
    /// <param name="requirements">The production requirements; at most 2000 characters, may be empty.</param>
    /// <param name="notes">The working notes; at most 2000 characters, may be empty.</param>
    /// <param name="references">The external references; at most 20 entries of 1 to 500 characters each.</param>
    /// <param name="createdBy">The creating user; required.</param>
    /// <param name="utcNow">The creation time in UTC.</param>
    /// <returns>The created asset.</returns>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public static GameAsset Create(
        Guid projectId,
        AssetCategory category,
        string name,
        string description,
        AssetStatus status,
        string requirements,
        string notes,
        IReadOnlyCollection<string> references,
        string createdBy,
        DateTimeOffset utcNow)
    {
        Guid guardedProjectId = Guard.AgainstEmpty(projectId, nameof(projectId));

        string guardedName = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(name, nameof(name)),
            NameMaxLength,
            nameof(name));

        string safeDescription = Guard.EnforceMaxLength(
            description ?? string.Empty,
            DescriptionMaxLength,
            nameof(description));

        string safeRequirements = Guard.EnforceMaxLength(
            requirements ?? string.Empty,
            RequirementsMaxLength,
            nameof(requirements));

        string safeNotes = Guard.EnforceMaxLength(
            notes ?? string.Empty,
            NotesMaxLength,
            nameof(notes));

        List<string> normalizedReferences = NormalizeReferences(references);

        string guardedCreatedBy = Guard.AgainstNullOrWhiteSpace(createdBy, nameof(createdBy));

        var asset = new GameAsset
        {
            ProjectId = guardedProjectId,
            Category = category,
            Name = guardedName,
            Description = safeDescription,
            Status = status,
            Requirements = safeRequirements,
            Notes = safeNotes,
            CreatedUtc = utcNow,
            CreatedBy = guardedCreatedBy,
            ModifiedUtc = utcNow,
            ModifiedBy = guardedCreatedBy
        };

        asset._references.AddRange(normalizedReferences);

        return asset;
    }

    /// <summary>
    /// Updates the asset, replacing its external references.
    /// </summary>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="description">The description; at most 4000 characters, may be empty.</param>
    /// <param name="status">The lifecycle status.</param>
    /// <param name="requirements">The production requirements; at most 2000 characters, may be empty.</param>
    /// <param name="notes">The working notes; at most 2000 characters, may be empty.</param>
    /// <param name="references">The external references; at most 20 entries of 1 to 500 characters each.</param>
    /// <param name="modifiedBy">The modifying user; required.</param>
    /// <param name="utcNow">The modification time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void Update(
        string name,
        string description,
        AssetStatus status,
        string requirements,
        string notes,
        IReadOnlyCollection<string> references,
        string modifiedBy,
        DateTimeOffset utcNow)
    {
        string guardedName = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(name, nameof(name)),
            NameMaxLength,
            nameof(name));

        string safeDescription = Guard.EnforceMaxLength(
            description ?? string.Empty,
            DescriptionMaxLength,
            nameof(description));

        string safeRequirements = Guard.EnforceMaxLength(
            requirements ?? string.Empty,
            RequirementsMaxLength,
            nameof(requirements));

        string safeNotes = Guard.EnforceMaxLength(
            notes ?? string.Empty,
            NotesMaxLength,
            nameof(notes));

        List<string> normalizedReferences = NormalizeReferences(references);

        string guardedModifiedBy = Guard.AgainstNullOrWhiteSpace(modifiedBy, nameof(modifiedBy));

        Name = guardedName;
        Description = safeDescription;
        Status = status;
        Requirements = safeRequirements;
        Notes = safeNotes;
        _references.Clear();
        _references.AddRange(normalizedReferences);
        ModifiedBy = guardedModifiedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Archives the asset. Archiving is soft: the record stays available for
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
    /// Restores an archived asset.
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

    private static List<string> NormalizeReferences(IReadOnlyCollection<string>? references)
    {
        if (references is null || references.Count == 0)
        {
            return [];
        }

        if (references.Count > ReferenceCountMax)
        {
            throw new DomainException($"References must not contain more than {ReferenceCountMax} entries.");
        }

        var normalized = new List<string>(references.Count);

        foreach (string reference in references)
        {
            if (string.IsNullOrWhiteSpace(reference) || reference.Length > ReferenceLengthMax)
            {
                throw new DomainException(
                    $"Each reference must contain between 1 and {ReferenceLengthMax} characters.");
            }

            normalized.Add(reference);
        }

        return normalized;
    }
}
