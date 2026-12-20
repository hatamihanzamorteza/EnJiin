namespace GameStudio.Domain;

/// <summary>
/// The camera perspective a game project uses.
/// </summary>
public enum CameraPerspective
{
    /// <summary>First-person view through the character's eyes.</summary>
    FirstPerson,

    /// <summary>Third-person view behind the character.</summary>
    ThirdPerson,

    /// <summary>Isometric view at an angled overhead camera.</summary>
    Isometric,

    /// <summary>Side-scrolling view.</summary>
    SideScrolling,

    /// <summary>Top-down view.</summary>
    TopDown
}
