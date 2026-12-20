namespace GameStudio.Domain;

/// <summary>
/// The narrative role a character plays in the story.
/// </summary>
public enum CharacterRole
{
    /// <summary>The central character of the story.</summary>
    Protagonist,

    /// <summary>The opposing force of the story.</summary>
    Antagonist,

    /// <summary>A supporting character in the story.</summary>
    Supporting,

    /// <summary>A character that travels and fights alongside the player.</summary>
    Companion,

    /// <summary>A character that guides or teaches another character.</summary>
    Mentor,

    /// <summary>A generic non-player character.</summary>
    NonPlayerCharacter,

    /// <summary>A hostile character fought by the player.</summary>
    Enemy,

    /// <summary>A role not covered by the predefined values.</summary>
    Other
}
