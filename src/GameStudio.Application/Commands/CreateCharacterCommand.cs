using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to create a new character inside a game project.
/// </summary>
/// <param name="Name">The display name; required, at most 100 characters.</param>
/// <param name="IsPlayableCharacter">Whether the character is playable.</param>
/// <param name="Age">The age in years; between 0 and 200, or null when unknown.</param>
/// <param name="Role">The narrative role.</param>
/// <param name="Summary">The short summary; at most 1000 characters, may be empty.</param>
public sealed record CreateCharacterCommand(
    string Name,
    bool IsPlayableCharacter,
    int? Age,
    CharacterRole Role,
    string Summary);
