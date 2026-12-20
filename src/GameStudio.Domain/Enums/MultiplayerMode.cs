namespace GameStudio.Domain;

/// <summary>
/// The multiplayer arrangement of a game project.
/// </summary>
public enum MultiplayerMode
{
    /// <summary>Single player only.</summary>
    None,

    /// <summary>Players cooperate towards shared goals.</summary>
    Cooperative,

    /// <summary>Players compete against each other.</summary>
    Competitive,

    /// <summary>Players share a persistent world.</summary>
    SharedWorld
}
