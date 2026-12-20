using GameStudio.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// An in-memory SQLite database with the audit interceptor wired in; new
/// contexts over the same open connection share the same data.
/// </summary>
internal sealed class SqliteTestDatabase : IDisposable
{
    private readonly SqliteConnection _connection;

    /// <summary>
    /// Initializes a new instance of the <see cref="SqliteTestDatabase"/>
    /// class, creates the schema and stamps a fixed clock and user.
    /// </summary>
    public SqliteTestDatabase()
    {
        Clock = new FakeClock(TestData.Now);

        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        Options = new DbContextOptionsBuilder<GameStudioDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new AuditSaveChangesInterceptor(
                new FakeCurrentUserContext("user-1", "tester"),
                Clock))
            .Options;

        using GameStudioDbContext setupContext = CreateContext();
        setupContext.Database.EnsureCreated();
    }

    /// <summary>Gets the fake clock shared by every context of this database.</summary>
    public FakeClock Clock { get; }

    /// <summary>Gets the options the contexts of this database are built from.</summary>
    public DbContextOptions<GameStudioDbContext> Options { get; }

    /// <summary>
    /// Creates a new context over the shared in-memory connection.
    /// </summary>
    /// <returns>The database context.</returns>
    public GameStudioDbContext CreateContext()
    {
        return new GameStudioDbContext(Options);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _connection.Dispose();
    }
}
