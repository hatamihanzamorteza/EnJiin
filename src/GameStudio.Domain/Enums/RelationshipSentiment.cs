namespace GameStudio.Domain;

/// <summary>
/// The emotional tone with which a source character regards a target
/// character.
/// </summary>
public enum RelationshipSentiment
{
    /// <summary>A favorable regard.</summary>
    Positive,

    /// <summary>An unfavorable regard.</summary>
    Negative,

    /// <summary>An indifferent regard.</summary>
    Neutral,

    /// <summary>A conflicted, ambivalent regard.</summary>
    Mixed
}
