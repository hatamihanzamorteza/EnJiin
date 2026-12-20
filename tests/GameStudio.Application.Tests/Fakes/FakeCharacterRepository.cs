using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="ICharacterRepository"/>.
/// </summary>
internal sealed class FakeCharacterRepository : ICharacterRepository
{
    private readonly List<Character> _characters = [];

    /// <summary>Gets the persisted characters, for assertions.</summary>
    public IReadOnlyList<Character> Characters => _characters;

    public Task AddAsync(Character character, CancellationToken cancellationToken)
    {
        _characters.Add(character);
        return Task.CompletedTask;
    }

    public Task<Character?> GetByIdAsync(Guid characterId, CancellationToken cancellationToken)
    {
        return Task.FromResult(_characters.FirstOrDefault(character => character.Id == characterId));
    }

    public Task<IReadOnlyList<Character>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<Character>>(
            [.. _characters.Where(character => character.ProjectId == projectId)]);
    }

    public Task<bool> SlugExistsInProjectAsync(Guid projectId, string slug, CancellationToken cancellationToken)
    {
        return Task.FromResult(_characters.Any(character =>
            character.ProjectId == projectId && character.Slug == slug));
    }
}
