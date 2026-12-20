using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// The aggregate root of a game pre-production project. Carries the
/// structured project definition: identity, creative direction, technical
/// choices and target platforms, together with audit and archive state. The
/// slug doubles as the folder name of the generated workspace.
/// </summary>
public sealed class GameProject : AggregateRoot, IAuditableEntity, ISoftDeletable
{
    private const int NameMaxLength = 100;
    private const int DescriptionMaxLength = 2000;
    private const int TargetAudienceMaxLength = 200;
    private const int TargetPerformanceMaxLength = 200;
    private const int ActorMaxLength = 100;

    private readonly List<Platform> _targetPlatforms = [];

    // Parameterless constructor for object materialization; domain code must
    // always create projects through Create.
    private GameProject()
    {
    }

    /// <summary>Gets the display name of the project.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the unique, kebab-case slug of the project.</summary>
    public ProjectSlug Slug { get; private set; } = null!; // assigned by Create or materialization

    /// <summary>Gets the free-text description of the project; may be empty.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Gets the primary genre of the project.</summary>
    public GameGenre Genre { get; private set; }

    /// <summary>Gets the production scale of the project.</summary>
    public GameScale Scale { get; private set; }

    /// <summary>Gets the engine the project is built with.</summary>
    public GameEngine Engine { get; private set; }

    /// <summary>Gets the camera perspective of the project.</summary>
    public CameraPerspective Perspective { get; private set; }

    /// <summary>Gets the multiplayer arrangement of the project.</summary>
    public MultiplayerMode Multiplayer { get; private set; }

    /// <summary>Gets the estimated development complexity of the project.</summary>
    public DevelopmentComplexity Complexity { get; private set; }

    /// <summary>Gets the visual style of the project.</summary>
    public VisualStyle VisualStyle { get; private set; }

    /// <summary>Gets the intended audience of the project; may be empty.</summary>
    public string TargetAudience { get; private set; } = string.Empty;

    /// <summary>Gets the intended performance target of the project; may be empty.</summary>
    public string TargetPerformance { get; private set; } = string.Empty;

    /// <summary>Gets the platforms the project targets; at least one is required.</summary>
    public IReadOnlyCollection<Platform> TargetPlatforms => _targetPlatforms.AsReadOnly();

    /// <summary>Gets the UTC time at which the project was created.</summary>
    public DateTimeOffset CreatedUtc { get; private set; }

    /// <summary>Gets the user who created the project.</summary>
    public string CreatedBy { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time of the last modification.</summary>
    public DateTimeOffset ModifiedUtc { get; private set; }

    /// <summary>Gets the user who performed the last modification.</summary>
    public string ModifiedBy { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether the project is archived.</summary>
    public bool IsDeleted { get; private set; }

    /// <summary>Gets the UTC time at which the project was archived, if any.</summary>
    public DateTimeOffset? DeletedUtc { get; private set; }

    /// <summary>
    /// Creates a new game project with a full definition and raises a
    /// <see cref="GameProjectCreatedDomainEvent"/>.
    /// </summary>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="slug">The kebab-case slug; must be a valid slug.</param>
    /// <param name="description">The free-text description; at most 2000 characters, may be empty.</param>
    /// <param name="genre">The primary genre.</param>
    /// <param name="scale">The production scale.</param>
    /// <param name="engine">The engine used.</param>
    /// <param name="perspective">The camera perspective.</param>
    /// <param name="multiplayer">The multiplayer arrangement.</param>
    /// <param name="complexity">The development complexity.</param>
    /// <param name="visualStyle">The visual style.</param>
    /// <param name="targetAudience">The intended audience; at most 200 characters, may be empty.</param>
    /// <param name="targetPerformance">The performance target; at most 200 characters, may be empty.</param>
    /// <param name="targetPlatforms">The target platforms; at least one is required.</param>
    /// <param name="createdBy">The creating user; required, at most 100 characters.</param>
    /// <param name="utcNow">The creation time in UTC.</param>
    /// <returns>The created project.</returns>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public static GameProject Create(
        string name,
        string slug,
        string description,
        GameGenre genre,
        GameScale scale,
        GameEngine engine,
        CameraPerspective perspective,
        MultiplayerMode multiplayer,
        DevelopmentComplexity complexity,
        VisualStyle visualStyle,
        string targetAudience,
        string targetPerformance,
        IReadOnlyCollection<Platform> targetPlatforms,
        string createdBy,
        DateTimeOffset utcNow)
    {
        string guardedName = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(name, nameof(name)),
            NameMaxLength,
            nameof(name));

        ProjectSlug guardedSlug = ProjectSlug.Create(slug);

        string safeDescription = Guard.EnforceMaxLength(
            description ?? string.Empty,
            DescriptionMaxLength,
            nameof(description));

        string safeTargetAudience = Guard.EnforceMaxLength(
            targetAudience ?? string.Empty,
            TargetAudienceMaxLength,
            nameof(targetAudience));

        string safeTargetPerformance = Guard.EnforceMaxLength(
            targetPerformance ?? string.Empty,
            TargetPerformanceMaxLength,
            nameof(targetPerformance));

        IReadOnlyCollection<Platform> platforms = Guard.AgainstEmpty(targetPlatforms, nameof(targetPlatforms));

        string guardedCreatedBy = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(createdBy, nameof(createdBy)),
            ActorMaxLength,
            nameof(createdBy));

        var project = new GameProject
        {
            Name = guardedName,
            Slug = guardedSlug,
            Description = safeDescription,
            Genre = genre,
            Scale = scale,
            Engine = engine,
            Perspective = perspective,
            Multiplayer = multiplayer,
            Complexity = complexity,
            VisualStyle = visualStyle,
            TargetAudience = safeTargetAudience,
            TargetPerformance = safeTargetPerformance,
            CreatedUtc = utcNow,
            CreatedBy = guardedCreatedBy,
            ModifiedUtc = utcNow,
            ModifiedBy = guardedCreatedBy
        };

        project._targetPlatforms.AddRange(platforms);

        project.RaiseDomainEvent(
            new GameProjectCreatedDomainEvent(project.Id, project.Name, project.Slug.Value));

        return project;
    }

    /// <summary>
    /// Updates the creative basics of the project.
    /// </summary>
    /// <param name="name">The display name; required, at most 100 characters.</param>
    /// <param name="description">The free-text description; at most 2000 characters, may be empty.</param>
    /// <param name="genre">The primary genre.</param>
    /// <param name="scale">The production scale.</param>
    /// <param name="targetAudience">The intended audience; at most 200 characters, may be empty.</param>
    /// <param name="modifiedBy">The modifying user; required, at most 100 characters.</param>
    /// <param name="utcNow">The modification time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void UpdateBasics(
        string name,
        string description,
        GameGenre genre,
        GameScale scale,
        string targetAudience,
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

        string safeTargetAudience = Guard.EnforceMaxLength(
            targetAudience ?? string.Empty,
            TargetAudienceMaxLength,
            nameof(targetAudience));

        string guardedModifiedBy = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(modifiedBy, nameof(modifiedBy)),
            ActorMaxLength,
            nameof(modifiedBy));

        Name = guardedName;
        Description = safeDescription;
        Genre = genre;
        Scale = scale;
        TargetAudience = safeTargetAudience;
        ModifiedBy = guardedModifiedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Updates the technical profile of the project, replacing the target
    /// platforms.
    /// </summary>
    /// <param name="engine">The engine used.</param>
    /// <param name="perspective">The camera perspective.</param>
    /// <param name="multiplayer">The multiplayer arrangement.</param>
    /// <param name="complexity">The development complexity.</param>
    /// <param name="visualStyle">The visual style.</param>
    /// <param name="targetPerformance">The performance target; at most 200 characters, may be empty.</param>
    /// <param name="targetPlatforms">The target platforms; at least one is required.</param>
    /// <param name="modifiedBy">The modifying user; required, at most 100 characters.</param>
    /// <param name="utcNow">The modification time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void UpdateTechnical(
        GameEngine engine,
        CameraPerspective perspective,
        MultiplayerMode multiplayer,
        DevelopmentComplexity complexity,
        VisualStyle visualStyle,
        string targetPerformance,
        IReadOnlyCollection<Platform> targetPlatforms,
        string modifiedBy,
        DateTimeOffset utcNow)
    {
        string safeTargetPerformance = Guard.EnforceMaxLength(
            targetPerformance ?? string.Empty,
            TargetPerformanceMaxLength,
            nameof(targetPerformance));

        IReadOnlyCollection<Platform> platforms = Guard.AgainstEmpty(targetPlatforms, nameof(targetPlatforms));

        string guardedModifiedBy = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(modifiedBy, nameof(modifiedBy)),
            ActorMaxLength,
            nameof(modifiedBy));

        Engine = engine;
        Perspective = perspective;
        Multiplayer = multiplayer;
        Complexity = complexity;
        VisualStyle = visualStyle;
        TargetPerformance = safeTargetPerformance;
        _targetPlatforms.Clear();
        _targetPlatforms.AddRange(platforms);
        ModifiedBy = guardedModifiedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Adds a target platform. Adding a platform the project already targets
    /// has no effect.
    /// </summary>
    /// <param name="platform">The platform to add.</param>
    public void AddTargetPlatform(Platform platform)
    {
        if (!_targetPlatforms.Contains(platform))
        {
            _targetPlatforms.Add(platform);
        }
    }

    /// <summary>
    /// Removes a target platform. Removing a platform the project does not
    /// target has no effect.
    /// </summary>
    /// <param name="platform">The platform to remove.</param>
    public void RemoveTargetPlatform(Platform platform)
    {
        _targetPlatforms.Remove(platform);
    }

    /// <summary>
    /// Archives the project. Archiving is soft: the record stays available
    /// for restore.
    /// </summary>
    /// <param name="archivedBy">The archiving user; required, at most 100 characters.</param>
    /// <param name="utcNow">The archive time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void Archive(string archivedBy, DateTimeOffset utcNow)
    {
        string guardedArchivedBy = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(archivedBy, nameof(archivedBy)),
            ActorMaxLength,
            nameof(archivedBy));

        IsDeleted = true;
        DeletedUtc = utcNow;
        ModifiedBy = guardedArchivedBy;
        ModifiedUtc = utcNow;
    }

    /// <summary>
    /// Restores an archived project.
    /// </summary>
    /// <param name="restoredBy">The restoring user; required, at most 100 characters.</param>
    /// <param name="utcNow">The restore time in UTC.</param>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public void Restore(string restoredBy, DateTimeOffset utcNow)
    {
        string guardedRestoredBy = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(restoredBy, nameof(restoredBy)),
            ActorMaxLength,
            nameof(restoredBy));

        IsDeleted = false;
        DeletedUtc = null;
        ModifiedBy = guardedRestoredBy;
        ModifiedUtc = utcNow;
    }
}
