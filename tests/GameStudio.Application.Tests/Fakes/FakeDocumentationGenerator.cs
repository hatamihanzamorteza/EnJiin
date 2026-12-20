using GameStudio.Domain;

namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IDocumentationGenerator"/> that
/// records every call and returns configurable file lists, and can be set to
/// throw to simulate generation failures.
/// </summary>
internal sealed class FakeDocumentationGenerator : IDocumentationGenerator
{
    /// <summary>Gets the projects whose structure generation was requested.</summary>
    public List<GameProject> ProjectStructureCalls { get; } = [];

    /// <summary>Gets the projects and characters whose file generation was requested.</summary>
    public List<(GameProject Project, Character Character)> CharacterFileCalls { get; } = [];

    /// <summary>Gets the relationship file generation requests.</summary>
    public List<(GameProject Project, CharacterRelationship Relationship, Character Source, Character Target)> RelationshipFileCalls { get; } = [];

    /// <summary>Gets the world entry file generation requests.</summary>
    public List<(GameProject Project, WorldEntry Entry)> WorldEntryFileCalls { get; } = [];

    /// <summary>Gets the asset file generation requests.</summary>
    public List<(GameProject Project, GameAsset Asset)> AssetFileCalls { get; } = [];

    /// <summary>Gets or sets the files returned for project structure generation.</summary>
    public IReadOnlyList<GeneratedFile> ProjectStructureFiles { get; set; } = [];

    /// <summary>Gets or sets the files returned for character file generation.</summary>
    public IReadOnlyList<GeneratedFile> CharacterFiles { get; set; } = [];

    /// <summary>Gets or sets the files returned for relationship file generation.</summary>
    public IReadOnlyList<GeneratedFile> RelationshipFiles { get; set; } = [];

    /// <summary>Gets or sets the files returned for world entry file generation.</summary>
    public IReadOnlyList<GeneratedFile> WorldEntryFiles { get; set; } = [];

    /// <summary>Gets or sets the files returned for asset file generation.</summary>
    public IReadOnlyList<GeneratedFile> AssetFiles { get; set; } = [];

    /// <summary>Gets or sets the exception thrown by project structure generation, if any.</summary>
    public Exception? ProjectStructureException { get; set; }

    /// <summary>Gets or sets the exception thrown by character file generation, if any.</summary>
    public Exception? CharacterFilesException { get; set; }

    /// <summary>Gets or sets the exception thrown by relationship file generation, if any.</summary>
    public Exception? RelationshipFileException { get; set; }

    /// <summary>Gets or sets the exception thrown by world entry file generation, if any.</summary>
    public Exception? WorldEntryFileException { get; set; }

    /// <summary>Gets or sets the exception thrown by asset file generation, if any.</summary>
    public Exception? AssetFileException { get; set; }

    public Task<IReadOnlyList<GeneratedFile>> GenerateProjectStructureAsync(
        GameProject project,
        CancellationToken cancellationToken)
    {
        ProjectStructureCalls.Add(project);
        ThrowIfConfigured(ProjectStructureException);

        return Task.FromResult(ProjectStructureFiles);
    }

    public Task<IReadOnlyList<GeneratedFile>> GenerateCharacterFilesAsync(
        GameProject project,
        Character character,
        CancellationToken cancellationToken)
    {
        CharacterFileCalls.Add((project, character));
        ThrowIfConfigured(CharacterFilesException);

        return Task.FromResult(CharacterFiles);
    }

    public Task<IReadOnlyList<GeneratedFile>> GenerateRelationshipFileAsync(
        GameProject project,
        CharacterRelationship relationship,
        Character source,
        Character target,
        CancellationToken cancellationToken)
    {
        RelationshipFileCalls.Add((project, relationship, source, target));
        ThrowIfConfigured(RelationshipFileException);

        return Task.FromResult(RelationshipFiles);
    }

    public Task<IReadOnlyList<GeneratedFile>> GenerateWorldEntryFileAsync(
        GameProject project,
        WorldEntry entry,
        CancellationToken cancellationToken)
    {
        WorldEntryFileCalls.Add((project, entry));
        ThrowIfConfigured(WorldEntryFileException);

        return Task.FromResult(WorldEntryFiles);
    }

    public Task<IReadOnlyList<GeneratedFile>> GenerateAssetFileAsync(
        GameProject project,
        GameAsset asset,
        CancellationToken cancellationToken)
    {
        AssetFileCalls.Add((project, asset));
        ThrowIfConfigured(AssetFileException);

        return Task.FromResult(AssetFiles);
    }

    private static void ThrowIfConfigured(Exception? exception)
    {
        if (exception is not null)
        {
            throw exception;
        }
    }
}
