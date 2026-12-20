using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IDocumentationRepository"/>.
/// </summary>
internal sealed class FakeDocumentationRepository : IDocumentationRepository
{
    private readonly List<DocumentationEntry> _entries = [];

    /// <summary>Gets the persisted registry entries, for assertions.</summary>
    public IReadOnlyList<DocumentationEntry> Entries => _entries;

    public Task AddRangeAsync(IEnumerable<DocumentationEntry> entries, CancellationToken cancellationToken)
    {
        _entries.AddRange(entries);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DocumentationEntry>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DocumentationEntry>>(
            [.. _entries.Where(entry => entry.ProjectId == projectId)]);
    }

    public Task RemoveRangeAsync(IEnumerable<DocumentationEntry> entries, CancellationToken cancellationToken)
    {
        foreach (DocumentationEntry entry in entries)
        {
            _entries.Remove(entry);
        }

        return Task.CompletedTask;
    }
}
