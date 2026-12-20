namespace GameStudio.Domain;

/// <summary>
/// The primary genre of a game project.
/// </summary>
public enum GameGenre
{
    /// <summary>Role-playing game with character progression.</summary>
    Rpg,

    /// <summary>Strategy game focused on planning and decision making.</summary>
    Strategy,

    /// <summary>Simulation game that models a system or activity.</summary>
    Simulation,

    /// <summary>Action game focused on reflexes and combat.</summary>
    Action,

    /// <summary>Adventure game driven by exploration and narrative.</summary>
    Adventure,

    /// <summary>Horror game built around tension and fear.</summary>
    Horror,

    /// <summary>A genre not covered by the predefined values.</summary>
    Other
}
