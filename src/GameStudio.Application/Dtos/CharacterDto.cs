using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The application-layer representation of a character.
/// </summary>
/// <param name="Id">The unique identifier of the character.</param>
/// <param name="ProjectId">The identifier of the owning project.</param>
/// <param name="Name">The display name of the character.</param>
/// <param name="Slug">The unique, kebab-case slug of the character within its project.</param>
/// <param name="IsPlayableCharacter">A value indicating whether the character is playable.</param>
/// <param name="Age">The age of the character in years, or null when unknown.</param>
/// <param name="Role">The narrative role of the character.</param>
/// <param name="Summary">The short summary of the character.</param>
/// <param name="CreatedUtc">The UTC time at which the character was created.</param>
/// <param name="ModifiedUtc">The UTC time of the last modification.</param>
/// <param name="IsArchived">A value indicating whether the character is archived.</param>
public sealed record CharacterDto(
    Guid Id,
    Guid ProjectId,
    string Name,
    string Slug,
    bool IsPlayableCharacter,
    int? Age,
    CharacterRole Role,
    string Summary,
    DateTimeOffset CreatedUtc,
    DateTimeOffset ModifiedUtc,
    bool IsArchived);
