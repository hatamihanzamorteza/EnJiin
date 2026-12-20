using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One row of the characters list: wraps a <see cref="CharacterDto"/> with
/// display-ready text.
/// </summary>
public sealed class CharacterItem
{
    /// <summary>Initializes a new instance of the <see cref="CharacterItem"/> class.</summary>
    /// <param name="character">The wrapped character.</param>
    public CharacterItem(CharacterDto character)
    {
        Dto = character;
    }

    /// <summary>Gets the wrapped character.</summary>
    public CharacterDto Dto { get; }

    /// <summary>Gets the character identifier.</summary>
    public Guid CharacterId => Dto.Id;

    /// <summary>Gets the display name of the character.</summary>
    public string Name => Dto.Name;

    /// <summary>Gets the display text of the narrative role.</summary>
    public string RoleText => EnumText.CharacterRoleName(Dto.Role);

    /// <summary>Gets the display text indicating whether the character is playable.</summary>
    public string IsPlayableText => Dto.IsPlayableCharacter ? "Playable" : "NPC";

    /// <summary>Gets the display text of the age, or a dash when unknown.</summary>
    public string AgeText => Dto.Age is { } age ? $"Age {age}" : "Age unknown";

    /// <summary>Gets the summary of the character.</summary>
    public string Summary => Dto.Summary;
}
