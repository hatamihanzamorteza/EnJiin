using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core database context of the EnJiin persistence layer. All mapping,
/// including the soft-delete query filters, is supplied by the
/// <c>IEntityTypeConfiguration</c> classes in the Configurations folder.
/// </summary>
public sealed class GameStudioDbContext : DbContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GameStudioDbContext"/>
    /// class.
    /// </summary>
    /// <param name="options">The context options, including the provider and interceptors.</param>
    public GameStudioDbContext(DbContextOptions<GameStudioDbContext> options)
        : base(options)
    {
    }

    /// <summary>Gets the persisted game project aggregates.</summary>
    public DbSet<GameProject> Projects => Set<GameProject>();

    /// <summary>Gets the persisted character aggregates.</summary>
    public DbSet<Character> Characters => Set<Character>();

    /// <summary>Gets the persisted character relationship aggregates.</summary>
    public DbSet<CharacterRelationship> CharacterRelationships => Set<CharacterRelationship>();

    /// <summary>Gets the persisted world bible entry aggregates.</summary>
    public DbSet<WorldEntry> WorldEntries => Set<WorldEntry>();

    /// <summary>Gets the persisted production asset aggregates.</summary>
    public DbSet<GameAsset> Assets => Set<GameAsset>();

    /// <summary>Gets the persisted documentation registry entries.</summary>
    public DbSet<DocumentationEntry> DocumentationEntries => Set<DocumentationEntry>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(GameStudioDbContext).Assembly);
    }
}
