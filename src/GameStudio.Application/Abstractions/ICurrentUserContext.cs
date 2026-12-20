namespace GameStudio.Application;

/// <summary>
/// Describes the user on whose behalf the current use case executes.
/// Implemented by the Infrastructure layer from the hosting environment.
/// </summary>
public interface ICurrentUserContext
{
    /// <summary>Gets the stable identifier of the acting user.</summary>
    string UserId { get; }

    /// <summary>Gets the display name of the acting user.</summary>
    string DisplayName { get; }
}
