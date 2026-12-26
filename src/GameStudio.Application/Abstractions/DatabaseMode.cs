namespace GameStudio.Application;

/// <summary>
/// How the application reaches its PostgreSQL database. Managed mode runs
/// a private local instance provisioned by the application; external mode
/// connects to a user-supplied server. The mode decides which conditional
/// component requirements apply: only managed mode needs a local
/// PostgreSQL installation.
/// </summary>
public enum DatabaseMode
{
    /// <summary>A private, local PostgreSQL instance started by the application (default).</summary>
    Managed,

    /// <summary>A user-supplied PostgreSQL server over the network.</summary>
    External,
}
