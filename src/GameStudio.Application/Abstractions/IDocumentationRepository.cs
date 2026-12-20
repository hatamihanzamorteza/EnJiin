using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Provides access to the persisted documentation registry. Entries are
/// registered whenever files are generated and are replaced wholesale on
/// regeneration. Implemented by the Persistence layer.
/// </summary>
public interface IDocumentationRepository
{
    /// <summary>Adds newly created registry entries to the store.</summary>
    /// <param name="entries">The entries to add.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task AddRangeAsync(IEnumerable<DocumentationEntry> entries, CancellationToken cancellationToken);

    /// <summary>Lists the registry entries of the specified project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of registry entries of the project.</returns>
    Task<IReadOnlyList<DocumentationEntry>> ListByProjectAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>Removes the specified registry entries from the store.</summary>
    /// <param name="entries">The entries to remove.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task RemoveRangeAsync(IEnumerable<DocumentationEntry> entries, CancellationToken cancellationToken);
}
