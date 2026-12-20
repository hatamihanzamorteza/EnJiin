using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.SharedKernel;

namespace GameStudio.UI.Tests;

/// <summary>
/// In-memory implementation of <see cref="IDocumentationService"/> with a
/// seeded registry and file contents.
/// </summary>
internal sealed class FakeDocumentationService : IDocumentationService
{
    /// <summary>Gets the registry entries returned by queries; seeded by tests.</summary>
    public List<DocumentationEntryDto> Entries { get; } = [];

    /// <summary>Gets the readable file contents keyed by relative path; seeded by tests.</summary>
    public Dictionary<string, string> FileContents { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the project identifier of the last regeneration, or null.</summary>
    public Guid? LastRegeneratedProjectId { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<DocumentationEntryDto>> ListFilesAsync(Guid projectId, CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<DocumentationEntryDto>>(
            [.. Entries.Where(entry => entry.ProjectId == projectId)]);
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<GeneratedFileDto>>> RegenerateProjectStructureAsync(Guid projectId, CancellationToken cancellationToken)
    {
        LastRegeneratedProjectId = projectId;

        return Task.FromResult(Result<IReadOnlyList<GeneratedFileDto>>.Success(
            [.. Entries
                .Where(entry => entry.ProjectId == projectId)
                .Select(entry => new GeneratedFileDto(entry.RelativePath, entry.Area))]));
    }

    /// <inheritdoc />
    public Task<Result<string>> ReadFileAsync(Guid projectId, string relativePath, CancellationToken cancellationToken)
    {
        if (!FileContents.TryGetValue(relativePath, out string? content))
        {
            return Task.FromResult(Result<string>.Failure(
                new Error("Documentation.FileNotFound", "The documentation file does not exist.")));
        }

        return Task.FromResult(Result<string>.Success(content));
    }
}
