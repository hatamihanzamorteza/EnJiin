namespace GameStudio.Domain;

/// <summary>
/// The engine a game project is built with.
/// </summary>
public enum GameEngine
{
    /// <summary>Epic Games Unreal Engine.</summary>
    UnrealEngine,

    /// <summary>Unity Technologies Unity engine.</summary>
    Unity,

    /// <summary>Godot Engine.</summary>
    Godot,

    /// <summary>A proprietary or in-house engine.</summary>
    Custom,

    /// <summary>An engine not covered by the predefined values.</summary>
    Other
}
