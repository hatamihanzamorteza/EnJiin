using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// Produces the markdown documentation files of a project workspace. The
/// generator combines the domain aggregates with the markdown templates and
/// writes into the workspace; every produced file is reported back so the
/// documentation registry can index it. Implemented by the Infrastructure
/// layer.
/// </summary>
public interface IDocumentationGenerator
{
    /// <summary>
    /// Generates the project structure files: the top-level overview and the
    /// ProjectDocumentation tree for the game, programming, art, animation,
    /// audio, production and asset areas.
    /// </summary>
    /// <param name="project">The project whose structure is generated.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The generated files, relative to the project workspace root.</returns>
    Task<IReadOnlyList<GeneratedFile>> GenerateProjectStructureAsync(GameProject project, CancellationToken cancellationToken);

    /// <summary>
    /// Generates the documentation files of a single character, for example
    /// identity, personality, history, appearance, abilities and gameplay
    /// role.
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="character">The character whose files are generated.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The generated files, relative to the project workspace root.</returns>
    Task<IReadOnlyList<GeneratedFile>> GenerateCharacterFilesAsync(GameProject project, Character character, CancellationToken cancellationToken);

    /// <summary>
    /// Generates the file describing one directional relationship, for
    /// example "ProjectDocumentation/relationships/a_to_b.md".
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="relationship">The relationship whose file is generated.</param>
    /// <param name="source">The character whose perspective is described.</param>
    /// <param name="target">The character being related to.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The generated files, relative to the project workspace root.</returns>
    Task<IReadOnlyList<GeneratedFile>> GenerateRelationshipFileAsync(GameProject project, CharacterRelationship relationship, Character source, Character target, CancellationToken cancellationToken);

    /// <summary>
    /// Generates the file describing a single world bible entry.
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="entry">The world entry whose file is generated.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The generated files, relative to the project workspace root.</returns>
    Task<IReadOnlyList<GeneratedFile>> GenerateWorldEntryFileAsync(GameProject project, WorldEntry entry, CancellationToken cancellationToken);

    /// <summary>
    /// Generates the file describing a single production asset. Assets carry
    /// no slug, so the file path is derived from the asset category and
    /// identifier, for example "Assets/Weapons/{Id:N}.md".
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="asset">The asset whose file is generated.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The generated files, relative to the project workspace root.</returns>
    Task<IReadOnlyList<GeneratedFile>> GenerateAssetFileAsync(GameProject project, GameAsset asset, CancellationToken cancellationToken);
}
