using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IWorldEntryRepository"/>.
/// </summary>
public sealed class WorldEntryRepository : IWorldEntryRepository
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorldEntryRepository"/>
    /// class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public WorldEntryRepository(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public async Task AddAsync(WorldEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await _context.WorldEntries.AddAsync(entry, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<WorldEntry?> GetByIdAsync(Guid entryId, CancellationToken cancellationToken)
    {
        return await _context.WorldEntries
            .FirstOrDefaultAsync(entry => entry.Id == entryId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<WorldEntry>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        List<WorldEntry> entries = await _context.WorldEntries
            .Where(entry => entry.ProjectId == projectId)
            .OrderBy(entry => entry.Kind)
            .ThenBy(entry => entry.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return entries;
    }

    /// <inheritdoc />
    public async Task<bool> SlugExistsInProjectAsync(Guid projectId, WorldEntryKind kind, string slug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slug);

        return await _context.WorldEntries
            .AnyAsync(entry => entry.ProjectId == projectId && entry.Kind == kind && entry.Slug == slug, cancellationToken)
            .ConfigureAwait(false);
    }
}
