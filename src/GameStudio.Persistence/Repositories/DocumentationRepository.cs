using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IDocumentationRepository"/>.
/// </summary>
public sealed class DocumentationRepository : IDocumentationRepository
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentationRepository"/>
    /// class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public DocumentationRepository(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public Task AddRangeAsync(IEnumerable<DocumentationEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // AddRangeAsync exists for stores whose key generation needs an async
        // round trip (for example HiLo sequences); registry identifiers are
        // client-generated, so the synchronous AddRange is equivalent and the
        // method only carries the async shape demanded by the abstraction.
        _context.DocumentationEntries.AddRange(entries);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentationEntry>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        List<DocumentationEntry> entries = await _context.DocumentationEntries
            .Where(entry => entry.ProjectId == projectId)
            .OrderBy(entry => entry.RelativePath)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return entries;
    }

    /// <inheritdoc />
    public Task RemoveRangeAsync(IEnumerable<DocumentationEntry> entries, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);

        // Removing tracked entities is a pure change-tracker operation; there
        // is nothing asynchronous to await before SaveChanges runs.
        _context.DocumentationEntries.RemoveRange(entries);

        return Task.CompletedTask;
    }
}
