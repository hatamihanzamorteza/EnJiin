namespace GameStudio.Domain;

/// <summary>
/// The nature of the bond between a source character and a target character.
/// </summary>
public enum RelationshipType
{
    /// <summary>Related by family ties.</summary>
    Family,

    /// <summary>Bound by friendship.</summary>
    Friend,

    /// <summary>Bound by a shared cause or loyalty.</summary>
    Ally,

    /// <summary>Bound by rivalry.</summary>
    Rival,

    /// <summary>Openly hostile towards each other.</summary>
    Enemy,

    /// <summary>One guides or teaches the other.</summary>
    Mentor,

    /// <summary>Bound by romantic affection.</summary>
    Romantic,

    /// <summary>Bound by a professional context.</summary>
    Professional,

    /// <summary>A relationship kind not covered by the predefined values.</summary>
    Other
}
