using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of
/// <see cref="ICharacterRelationshipRepository"/>.
/// </summary>
public sealed class CharacterRelationshipRepository : ICharacterRelationshipRepository
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="CharacterRelationshipRepository"/> class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public CharacterRelationshipRepository(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public async Task AddAsync(CharacterRelationship relationship, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(relationship);

        await _context.CharacterRelationships.AddAsync(relationship, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<CharacterRelationship?> GetByIdAsync(Guid relationshipId, CancellationToken cancellationToken)
    {
        return await _context.CharacterRelationships
            .FirstOrDefaultAsync(relationship => relationship.Id == relationshipId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CharacterRelationship>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        List<CharacterRelationship> relationships = await _context.CharacterRelationships
            .Where(relationship => relationship.ProjectId == projectId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Ordering by DateTimeOffset is not translatable on every provider
        // (SQLite stores it as text), so the full list is ordered in memory.
        // The repository returns the complete list either way.
        return [.. relationships
            .OrderBy(relationship => relationship.CreatedUtc)];
    }

    /// <inheritdoc />
    public async Task<bool> ExistsBetweenAsync(Guid sourceCharacterId, Guid targetCharacterId, CancellationToken cancellationToken)
    {
        return await _context.CharacterRelationships
            .AnyAsync(relationship =>
                relationship.SourceCharacterId == sourceCharacterId
                && relationship.TargetCharacterId == targetCharacterId,
                cancellationToken)
            .ConfigureAwait(false);
    }
}
