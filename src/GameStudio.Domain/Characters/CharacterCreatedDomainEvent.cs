using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// Raised when a new character is created.
/// </summary>
public sealed class CharacterCreatedDomainEvent : DomainEvent
{
    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="CharacterCreatedDomainEvent"/> class.
    /// </summary>
    /// <param name="projectId">The identifier of the owning project.</param>
    /// <param name="characterId">The identifier of the created character.</param>
    /// <param name="name">The name of the created character.</param>
    public CharacterCreatedDomainEvent(Guid projectId, Guid characterId, string name)
    {
        ProjectId = projectId;
        CharacterId = characterId;
        Name = name;
    }

    /// <summary>Gets the identifier of the owning project.</summary>
    public readonly Guid ProjectId;

    /// <summary>Gets the identifier of the created character.</summary>
    public readonly Guid CharacterId;

    /// <summary>Gets the name of the created character.</summary>
    public readonly string Name;
}
