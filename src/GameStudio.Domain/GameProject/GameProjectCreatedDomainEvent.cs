using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// Raised when a new game project is created.
/// </summary>
public sealed class GameProjectCreatedDomainEvent : DomainEvent
{
    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="GameProjectCreatedDomainEvent"/> class.
    /// </summary>
    /// <param name="projectId">The identifier of the created project.</param>
    /// <param name="name">The name of the created project.</param>
    /// <param name="slug">The slug of the created project.</param>
    public GameProjectCreatedDomainEvent(Guid projectId, string name, string slug)
    {
        ProjectId = projectId;
        Name = name;
        Slug = slug;
    }

    /// <summary>Gets the identifier of the created project.</summary>
    public readonly Guid ProjectId;

    /// <summary>Gets the name of the created project.</summary>
    public readonly string Name;

    /// <summary>Gets the slug of the created project.</summary>
    public readonly string Slug;
}
