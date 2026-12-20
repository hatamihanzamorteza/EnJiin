using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The command to partially update a character. Only fields that are not
/// null are applied; null means "leave the current value unchanged".
/// </summary>
/// <param name="Name">The new display name; at most 100 characters, or null to keep the current name.</param>
/// <param name="IsPlayableCharacter">The new playable flag, or null to keep the current flag.</param>
/// <param name="Age">The new age; between 0 and 200, or null to keep the current age.</param>
/// <param name="Role">The new narrative role, or null to keep the current role.</param>
/// <param name="Summary">The new summary; at most 1000 characters, or null to keep the current summary.</param>
public sealed record UpdateCharacterCommand(
    string? Name,
    bool? IsPlayableCharacter,
    int? Age,
    CharacterRole? Role,
    string? Summary);
