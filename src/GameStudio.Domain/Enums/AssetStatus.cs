namespace GameStudio.Domain;

/// <summary>
/// The lifecycle stage of a game asset.
/// </summary>
public enum AssetStatus
{
    /// <summary>Suggested but not yet designed.</summary>
    Proposed,

    /// <summary>Concept exploration in progress.</summary>
    Concept,

    /// <summary>Active production.</summary>
    InProgress,

    /// <summary>Submitted for review.</summary>
    Review,

    /// <summary>Reviewed and signed off.</summary>
    Approved,

    /// <summary>Finished and ready to ship.</summary>
    Final,

    /// <summary>No longer used.</summary>
    Deprecated
}
