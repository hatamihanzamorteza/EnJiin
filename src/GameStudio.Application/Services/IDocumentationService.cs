using GameStudio.SharedKernel;

namespace GameStudio.Application;

/// <summary>
/// The use cases around the generated documentation workspace: listing the
/// registered files, regenerating the project structure and reading
/// registered file content.
/// </summary>
public interface IDocumentationService
{
    /// <summary>Lists the registered documentation files of a project.</summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The list of registered documentation files.</returns>
    Task<IReadOnlyList<DocumentationEntryDto>> ListFilesAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Regenerates the project structure files and replaces the registry
    /// entries of all structural areas (project, game, programming, art,
    /// animation, audio, production and assets). Registry entries of
    /// characters, relationships and world entries stay untouched.
    /// </summary>
    /// <param name="projectId">The identifier of the project to regenerate.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The regenerated files, a not-found error or a generation failure.</returns>
    Task<Result<IReadOnlyList<GeneratedFileDto>>> RegenerateProjectStructureAsync(Guid projectId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the content of a documentation file. Only files registered for
    /// the project are readable; the workspace root is combined with the
    /// registered relative path, so no path outside the workspace can be
    /// reached.
    /// </summary>
    /// <param name="projectId">The owning project identifier.</param>
    /// <param name="relativePath">The workspace-relative path of the file to read, with forward slashes.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The file content, or a not-found, not-registered or read error.</returns>
    Task<Result<string>> ReadFileAsync(Guid projectId, string relativePath, CancellationToken cancellationToken);
}
