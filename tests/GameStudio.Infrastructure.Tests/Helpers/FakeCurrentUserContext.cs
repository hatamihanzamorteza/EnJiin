using GameStudio.Application;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// User context implementation with a fixed identity.
/// </summary>
internal sealed class FakeCurrentUserContext : ICurrentUserContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FakeCurrentUserContext"/>
    /// class.
    /// </summary>
    /// <param name="userId">The fixed user identifier.</param>
    /// <param name="displayName">The fixed display name.</param>
    public FakeCurrentUserContext(string userId, string displayName)
    {
        UserId = userId;
        DisplayName = displayName;
    }

    /// <summary>Gets the fixed user identifier.</summary>
    public string UserId { get; }

    /// <summary>Gets the fixed display name.</summary>
    public string DisplayName { get; }
}
