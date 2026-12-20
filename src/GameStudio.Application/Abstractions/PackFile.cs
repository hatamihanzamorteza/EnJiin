namespace GameStudio.Application;

/// <summary>
/// A single file rendered by a <see cref="TemplatePack"/>.
/// </summary>
/// <param name="Path">The output path of the file, relative to the ProjectDocumentation directory, with forward slashes.</param>
/// <param name="Template">The identifier of the markdown template the file is rendered from.</param>
public sealed record PackFile(
    string Path,
    string Template);
