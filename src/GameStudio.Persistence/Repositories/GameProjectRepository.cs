using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IGameProjectRepository"/>.
/// </summary>
public sealed class GameProjectRepository : IGameProjectRepository
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="GameProjectRepository"/>
    /// class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public GameProjectRepository(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public async Task AddAsync(GameProject project, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(project);

        await _context.Projects.AddAsync(project, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<GameProject?> GetByIdAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return await _context.Projects
            .FirstOrDefaultAsync(project => project.Id == projectId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GameProject>> ListAsync(CancellationToken cancellationToken)
    {
        List<GameProject> projects = await _context.Projects
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Ordering by DateTimeOffset is not translatable on every provider
        // (SQLite stores it as text), so the full list is ordered in memory.
        // The repository returns the complete list either way.
        return [.. projects
            .OrderByDescending(project => project.ModifiedUtc)];
    }

    /// <inheritdoc />
    public async Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slug);

        // The comparison value is materialized once so EF parameterizes it
        // through the configured value converter of the slug property.
        ProjectSlug slugValue = ProjectSlug.Create(slug);

        return await _context.Projects
            .AnyAsync(project => project.Slug == slugValue, cancellationToken)
            .ConfigureAwait(false);
    }
}
