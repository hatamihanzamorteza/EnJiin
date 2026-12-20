using GameStudio.Domain;

namespace GameStudio.Contracts;

/// <summary>
/// The wire representation of a file generated into a project workspace.
/// </summary>
/// <param name="RelativePath">The workspace-relative path of the file, with forward slashes.</param>
/// <param name="Area">The documentation area the file belongs to.</param>
public sealed record GeneratedFileResponse(
    string RelativePath,
    DocumentationArea Area);
