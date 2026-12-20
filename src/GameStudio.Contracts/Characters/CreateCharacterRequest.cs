using GameStudio.Domain;

namespace GameStudio.Contracts;

/// <summary>
/// The request to create a new character inside a game project.
/// </summary>
/// <param name="Name">The display name of the character; required, at most 100 characters.</param>
/// <param name="IsPlayableCharacter">A value indicating whether the character is playable.</param>
/// <param name="Age">The age of the character in years; between 0 and 200, or null when unknown.</param>
/// <param name="Role">The narrative role of the character.</param>
/// <param name="Summary">The short summary of the character; at most 1000 characters, may be empty.</param>
public sealed record CreateCharacterRequest(
    string Name,
    bool IsPlayableCharacter,
    int? Age,
    CharacterRole Role,
    string Summary);
