namespace GameStudio.Domain;

/// <summary>
/// The estimated development complexity of a game project.
/// </summary>
public enum DevelopmentComplexity
{
    /// <summary>Low complexity; a small, well understood scope.</summary>
    Low,

    /// <summary>Medium complexity; some systems need careful design.</summary>
    Medium,

    /// <summary>High complexity; many interdependent systems.</summary>
    High,

    /// <summary>Very high complexity; highest risk and coordination effort.</summary>
    VeryHigh
}
