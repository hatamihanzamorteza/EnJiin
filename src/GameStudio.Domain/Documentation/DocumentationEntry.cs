using GameStudio.SharedKernel;

namespace GameStudio.Domain;

/// <summary>
/// Registry entry for one generated documentation file inside the project
/// workspace, so the workspace can be indexed and rebuilt later. Entries are
/// replaced wholesale on regeneration, hence they carry no audit or
/// soft-delete state.
/// </summary>
public sealed class DocumentationEntry : Entity
{
    private const int RelativePathMaxLength = 500;

    private static readonly char[] PathSeparators = ['/', '\\'];

    // Parameterless constructor for object materialization; domain code must
    // always create entries through Create.
    private DocumentationEntry()
    {
    }

    /// <summary>Gets the identifier of the owning project.</summary>
    public Guid ProjectId { get; private set; }

    /// <summary>Gets the documentation area the file belongs to.</summary>
    public DocumentationArea Area { get; private set; }

    /// <summary>Gets the workspace-relative path of the generated file.</summary>
    public string RelativePath { get; private set; } = string.Empty;

    /// <summary>Gets the UTC time at which the file was generated.</summary>
    public DateTimeOffset GeneratedUtc { get; private set; }

    /// <summary>
    /// Creates a new documentation entry.
    /// </summary>
    /// <param name="projectId">The owning project; must not be empty.</param>
    /// <param name="area">The documentation area the file belongs to.</param>
    /// <param name="relativePath">The workspace-relative path; required, at most 500 characters, must not escape the workspace.</param>
    /// <param name="generatedUtc">The generation time in UTC.</param>
    /// <returns>The created documentation entry.</returns>
    /// <exception cref="DomainException">Any guard is violated.</exception>
    public static DocumentationEntry Create(
        Guid projectId,
        DocumentationArea area,
        string relativePath,
        DateTimeOffset generatedUtc)
    {
        Guid guardedProjectId = Guard.AgainstEmpty(projectId, nameof(projectId));

        string guardedRelativePath = Guard.EnforceMaxLength(
            Guard.AgainstNullOrWhiteSpace(relativePath, nameof(relativePath)),
            RelativePathMaxLength,
            nameof(relativePath));

        EnsureRelativeWorkspacePath(guardedRelativePath);

        return new DocumentationEntry
        {
            ProjectId = guardedProjectId,
            Area = area,
            RelativePath = guardedRelativePath,
            GeneratedUtc = generatedUtc
        };
    }

    /// <summary>
    /// Marks the entry as regenerated, updating the generation timestamp.
    /// </summary>
    /// <param name="generatedUtc">The new generation time in UTC.</param>
    public void MarkRegenerated(DateTimeOffset generatedUtc)
    {
        GeneratedUtc = generatedUtc;
    }

    private static void EnsureRelativeWorkspacePath(string relativePath)
    {
        bool isRooted = relativePath[0] is '/' or '\\'
            || (relativePath.Length > 1
                && char.IsAsciiLetter(relativePath[0])
                && relativePath[1] == ':');

        bool escapesWorkspace = relativePath
            .Split(PathSeparators)
            .Any(segment => segment == "..");

        if (isRooted || escapesWorkspace)
        {
            throw new DomainException(
                $"{nameof(relativePath)} must be a relative path inside the project workspace.");
        }
    }
}
