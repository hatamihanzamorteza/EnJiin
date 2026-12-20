namespace GameStudio.Contracts;

/// <summary>
/// The response carrying the content of a documentation file read from a
/// project workspace.
/// </summary>
/// <param name="RelativePath">The workspace-relative path of the file, with forward slashes.</param>
/// <param name="Content">The text content of the file.</param>
public sealed record DocumentationContentResponse(
    string RelativePath,
    string Content);
