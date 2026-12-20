using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// A character that belongs to a game project. Carries the structured
/// identity used for indexing and relationships; rich narrative data lives
/// in the generated markdown workspace, not in columns.
/// </summary>
public sealed class Character : AggregateRoot, IAuditableEntity, ISoftDeletable
{
    private const int NameMaxLength = 100;
    private const int SummaryMaxLength = 1000;
    private const int MinAge = 0;
    private const int MaxAge = 200;

    // Parameterless constructor for object materialization; domain code must
    // always create characters through Create.
    private Character()
    {
    }

    /// <summary>Gets the identifier of the owning project.</summary>
    public Guid ProjectId { get; private set; }

    /// <summary>Gets the display name of the character.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the unique, kebab-case slug of the character.</summary>
    public string Slug { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the character is playable.</summary>
    public bool IsPlayableCharacter { get; private set; }

    /// <summary>Gets the age of the character in years, if known; between 0 and 200.</summary>
    public int? Age { get; private set; }

    /// <summary>Gets the narrative role of the character.</summary>
    public CharacterRole Role { get; private set; }

    /// <summary>Gets the short summary of the character; may be empty.</summary>
    public string Summary { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time at which the character was created.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Gets the user who created the character.</summary>
    public string CreatedBy { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time of the last modification.</summary>
    public DateTimeOffset ModifiedUtc { get; private set; }

    /// <summary>Gets the user who performed the last modification.</summary>
    public string ModifiedBy { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the character is archived.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>Gets the UTC time at which the character was archived, if any.</summary>
    public DateTimeOffset? DeletedUtc { get; private set; }

    /// <summary>
    /// Creates a new character and raises a
    /// <see cref="CharacterCreatedDomainEvent"/>.
    /// </summary>
    /// <param name="projectId">The owning project; must not be empty.</param>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="slug">The kebab-case slug; must be a valid slug.</param>
    /// <param name="isPlayableCharacter">Whether the character is playable.</param>
    /// <param name="age">The age in years; between 0 and 200, or null when unknown.</param>
    /// <param name="role">The narrative role.</param>
    /// <param name="summary">The short summary; at most 1000 characters, may be empty.</param>
    /// <param name="createdBy">The creating user; required.</param>
    /// <param name="utcNow">The creation time in UTC.</param>
    /// <returns>The created character.</returns>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public static Character Create(
        Guid projectId,
        string name,
        string slug,
        bool isPlayableCharacter,
        int? age,
        CharacterRole role,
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

        int? guardedAge = age.HasValue
            ? Guard.AgainstOutOfRange(age.Value, MinAge, MaxAge, nameof(age))
            : null;

        string safeSummary = Guard.EnforceMaxLength(
            summary ?? string.Empty,
            SummaryMaxLength,
            nameof(summary));

        string guardedCreatedBy = Guard.AgainstNullOrWhiteSpace(createdBy, nameof(createdBy));

        var character = new Character
        {
            ProjectId = guardedProjectId,
            Name = guardedName,
            Slug = guardedSlug,
            IsPlayableCharacter = isPlayableCharacter,
            Age = guardedAge,
            Role = role,
            Summary = safeSummary,
            CreatedUtc = utcNow,
            CreatedBy = guardedCreatedBy,
            ModifiedUtc = utcNow,
            ModifiedBy = guardedCreatedBy
        };

        character.RaiseDomainEvent(
            new CharacterCreatedDomainEvent(guardedProjectId, character.Id, guardedName));

        return character;
    }

    /// <summary>
    /// Updates the profile of the character.
    /// </summary>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="isPlayableCharacter">Whether the character is playable.</param>
    /// <param name="age">The age in years; between 0 and 200, or null when unknown.</param>
    /// <param name="role">The narrative role.</param>
    /// <param name="summary">The short summary; at most 1000 characters, may be empty.</param>
    /// <param name="modifiedBy">The modifying user; required.</param>
    /// <param name="utcNow">The modification time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void UpdateProfile(
        string name,
        bool isPlayableCharacter,
        int? age,
        CharacterRole role,
        string summary,
        string modifiedBy,
        DateTimeOffset utcNow)
    {
        string guardedName = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(name, nameof(name)),
            NameMaxLength,
            nameof(name));

        int? guardedAge = age.HasValue
            ? Guard.AgainstOutOfRange(age.Value, MinAge, MaxAge, nameof(age))
            : null;

        string safeSummary = Guard.EnforceMaxLength(
            summary ?? string.Empty,
            SummaryMaxLength,
            nameof(summary));

        string guardedModifiedBy = Guard.AgainstNullOrWhiteSpace(modifiedBy, nameof(modifiedBy));

        Name = guardedName;
        IsPlayableCharacter = isPlayableCharacter;
        Age = guardedAge;
        Role = role;
        Summary = safeSummary;
        ModifiedBy = guardedModifiedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Archives the character. Archiving is soft: the record stays available
    /// for restore.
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
    /// Restores an archived character.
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
                $"The slug '{guardedSlug}' is not valid. A slug must be kebab-case, for example 'aria-the-hero'.");
        }

        return guardedSlug;
    }
}
