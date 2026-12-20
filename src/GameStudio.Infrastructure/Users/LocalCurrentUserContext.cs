using GameStudio.Application;

namespace GameStudio.Infrastructure;

/// <summary>
/// The acting user of a single-user, local workspace.
/// </summary>
/// <remarks>
/// <para>
/// EnJiin currently runs as a local desktop application with exactly one
/// user, so every action is attributed to the local identity. Hosts replace
/// this registration with a real identity source (for example ASP.NET
/// authentication) once multi-user support lands.
/// </para>
/// </remarks>
public sealed class LocalCurrentUserContext : ICurrentUserContext
{
    /// <summary>Gets the stable identifier of the local user.</summary>
    public string UserId => "local";

    /// <summary>Gets the display name of the local user.</summary>
    public string DisplayName => "local";
}
