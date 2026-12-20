using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.Application;

/// <summary>
/// The use cases that manage the world bible entries (locations, factions,
/// items, quests and mechanics) of a project, including the generation of
/// their documentation files.
/// </summary>
public interface IWorldService
{
    /// <summary>
    /// Creates a new world bible entry inside a project, persists it and
    /// generates its documentation file. When generation fails, the entry
    /// itself stays created and the failure is reported with the
    /// <c>World.DocumentationFailed</c> error code.
    /// </summary>
    /// <param name="projectId">The identifier of the owning project.</param>
    /// <param name="command">The creation command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The created world entry, or the collected validation and precondition errors.</returns>
    Task<Result<WorldEntryDto>> CreateWorldEntryAsync(Guid projectId, CreateWorldEntryCommand command, CancellationToken cancellationToken);

    /// <summary>
    /// Updates a world entry by applying all non-null fields of the command;
    /// null fields keep their current values.
    /// </summary>
    /// <param name="entryId">The identifier of the world entry to update.</param>
    /// <param name="command">The update command.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The updated world entry, or a not-found error.</returns>
    Task<Result<WorldEntryDto>> UpdateWorldEntryAsync(Guid entryId, UpdateWorldEntryCommand command, CancellationToken cancellationToken);

    /// <summary>Archives (soft deletes) a world entry.</summary>
    /// <param name="entryId">The identifier of the world entry to archive.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or a not-found error.</returns>
    Task<Result> ArchiveWorldEntryAsync(Guid entryId, CancellationToken cancellationToken);

    /// <summary>Lists the live world entries of the specified project, optionally filtered by kind.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="kind">The kind to filter by, or null to list all kinds.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of matching live world entries.</returns>
    Task<IReadOnlyList<WorldEntryDto>> ListWorldEntriesAsync(Guid projectId, WorldEntryKind? kind, CancellationToken cancellationToken);

    /// <summary>Loads the world entry with the specified identifier.</summary>
    /// <param name="entryId">The world entry identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The world entry, or null when it does not exist.</returns>
    Task<WorldEntryDto?> GetWorldEntryAsync(Guid entryId, CancellationToken cancellationToken);
}
