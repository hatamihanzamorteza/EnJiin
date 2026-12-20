namespace GameStudio.Contracts;

/// <summary>
/// The response returned after a project was created: the persisted project
/// together with the documentation files generated for it.
/// </summary>
/// <param name="Project">The created project.</param>
/// <param name="GeneratedFiles">The documentation files generated into the project workspace.</param>
public sealed record CreatedProjectResponse(
    ProjectResponse Project,
    IReadOnlyList<GeneratedFileResponse> GeneratedFiles);
