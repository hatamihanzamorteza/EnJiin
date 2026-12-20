using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GameStudio.Persistence;

/// <summary>
/// Builds the <see cref="GameStudioDbContext"/> at design time for
/// `dotnet ef` migrations, without an interceptor and without a
/// configured host.
/// </summary>
/// <remarks>
/// <para>
/// The connection string is taken from the GAMESTUDIO_CONNECTION_STRING
/// environment variable, falling back to a documented development default
/// (a local PostgreSQL instance with a "gamestudio" database and user).
/// </para>
/// <para>
/// No interceptor is registered: design time never saves, so audit
/// stamping is irrelevant here.
/// </para>
/// </remarks>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<GameStudioDbContext>
{
    private const string ConnectionStringEnvironmentVariable = "GAMESTUDIO_CONNECTION_STRING";

    private const string DevelopmentConnectionString =
        "Host=localhost;Port=5432;Database=gamestudio;Username=gamestudio;Password=gamestudio";

    /// <summary>
    /// Creates a design-time instance of the
    /// <see cref="GameStudioDbContext"/> configured for PostgreSQL.
    /// </summary>
    /// <param name="args">Arguments provided by the design-time host; unused.</param>
    /// <returns>The design-time database context.</returns>
    public GameStudioDbContext CreateDbContext(string[] args)
    {
        string connectionString =
            Environment.GetEnvironmentVariable(ConnectionStringEnvironmentVariable)
            ?? DevelopmentConnectionString;

        DbContextOptionsBuilder<GameStudioDbContext> optionsBuilder = new();
        optionsBuilder.UseNpgsql(connectionString);

        return new GameStudioDbContext(optionsBuilder.Options);
    }
}
