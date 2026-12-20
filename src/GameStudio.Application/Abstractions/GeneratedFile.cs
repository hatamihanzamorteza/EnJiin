using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// A documentation file produced by <see cref="IDocumentationGenerator"/>
/// into a project workspace, reported back for registration in the
/// documentation registry.
/// </summary>
/// <param name="RelativePath">The path of the file relative to the project workspace root, with forward slashes.</param>
/// <param name="Area">The documentation area the file belongs to.</param>
public sealed record GeneratedFile(
    string RelativePath,
    DocumentationArea Area);
