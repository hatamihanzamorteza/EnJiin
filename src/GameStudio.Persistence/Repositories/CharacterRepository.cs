using GameStudio.Application;
using GameStudio.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="ICharacterRepository"/>.
/// </summary>
public sealed class CharacterRepository : ICharacterRepository
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="CharacterRepository"/>
    /// class.
    /// </summary>
    /// <param name="context">The database context.</param>
    public CharacterRepository(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public async Task AddAsync(Character character, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(character);

        await _context.Characters.AddAsync(character, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Character?> GetByIdAsync(Guid characterId, CancellationToken cancellationToken)
    {
        return await _context.Characters
            .FirstOrDefaultAsync(character => character.Id == characterId, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Character>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        List<Character> characters = await _context.Characters
            .Where(character => character.ProjectId == projectId)
            .OrderBy(character => character.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return characters;
    }

    /// <inheritdoc />
    public async Task<bool> SlugExistsInProjectAsync(Guid projectId, string slug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slug);

        return await _context.Characters
            .AnyAsync(character => character.ProjectId == projectId && character.Slug == slug, cancellationToken)
            .ConfigureAwait(false);
    }
}
