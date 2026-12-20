using GameStudio.Domain;

namespace GameStudio.Application;

/// <summary>
/// The application-layer representation of a file generated into a project
/// workspace.
/// </summary>
/// <param name="RelativePath">The workspace-relative path of the file, with forward slashes.</param>
/// <param name="Area">The documentation area the file belongs to.</param>
public sealed record GeneratedFileDto(
    string RelativePath,
    DocumentationArea Area);
