using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IWorldEntryRepository"/>. Slug
/// uniqueness is scoped to the project and the entry kind.
/// </summary>
internal sealed class FakeWorldEntryRepository : IWorldEntryRepository
{
    private readonly List<WorldEntry> _entries = [];

    /// <summary>Gets the persisted world entries, for assertions.</summary>
    public IReadOnlyList<WorldEntry> Entries => _entries;

    public Task AddAsync(WorldEntry entry, CancellationToken cancellationToken)
    {
        _entries.Add(entry);
        return Task.CompletedTask;
    }

    public Task<WorldEntry?> GetByIdAsync(Guid entryId, CancellationToken cancellationToken)
    {
        return Task.FromResult(_entries.FirstOrDefault(entry => entry.Id == entryId));
    }

    public Task<IReadOnlyList<WorldEntry>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<WorldEntry>>(
            [.. _entries.Where(entry => entry.ProjectId == projectId)]);
    }

    public Task<bool> SlugExistsInProjectAsync(
        Guid projectId,
        WorldEntryKind kind,
        string slug,
        CancellationToken cancellationToken)
    {
        return Task.FromResult(_entries.Any(entry =>
            entry.ProjectId == projectId && entry.Kind == kind && entry.Slug == slug));
    }
}
