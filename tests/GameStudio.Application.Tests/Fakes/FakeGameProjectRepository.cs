using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IGameProjectRepository"/>.
/// </summary>
internal sealed class FakeGameProjectRepository : IGameProjectRepository
{
    private readonly List<GameProject> _projects = [];

    /// <summary>Gets the persisted projects, for assertions.</summary>
    public IReadOnlyList<GameProject> Projects => _projects;

    public Task AddAsync(GameProject project, CancellationToken cancellationToken)
    {
        _projects.Add(project);
        return Task.CompletedTask;
    }

    public Task<GameProject?> GetByIdAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult(_projects.FirstOrDefault(project => project.Id == projectId));
    }

    public Task<IReadOnlyList<GameProject>> ListAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<GameProject>>([.. _projects]);
    }

    public Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken)
    {
        return Task.FromResult(_projects.Any(project => project.Slug.Value == slug));
    }
}
