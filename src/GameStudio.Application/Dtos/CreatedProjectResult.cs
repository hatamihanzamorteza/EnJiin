namespace GameStudio.Application;

/// <summary>
/// The outcome of creating a project: the persisted project together with
/// the documentation files generated for it.
/// </summary>
/// <param name="Project">The created project.</param>
/// <param name="GeneratedFiles">The documentation files generated into the project workspace.</param>
public sealed record CreatedProjectResult(
    ProjectDto Project,
    IReadOnlyList<GeneratedFileDto> GeneratedFiles);
