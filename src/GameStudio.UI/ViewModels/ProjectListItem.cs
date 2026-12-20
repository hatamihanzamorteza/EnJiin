using GameStudio.Application;

namespace GameStudio.UI.ViewModels;

/// <summary>
/// One row of the projects page: wraps a <see cref="ProjectDto"/> with
/// display-ready text.
/// </summary>
public sealed class ProjectListItem
{
    /// <summary>Initializes a new instance of the <see cref="ProjectListItem"/> class.</summary>
    /// <param name="project">The wrapped project.</param>
    public ProjectListItem(ProjectDto project)
    {
        Dto = project;
    }

    /// <summary>Gets the wrapped project.</summary>
    public ProjectDto Dto { get; }

    /// <summary>Gets the project identifier.</summary>
    public Guid ProjectId => Dto.Id;

    /// <summary>Gets the display name of the project.</summary>
    public string Name => Dto.Name;

    /// <summary>Gets the display text of the genre.</summary>
    public string GenreText => EnumText.Genre(Dto.Genre);

    /// <summary>Gets the display text of the scale.</summary>
    public string ScaleText => EnumText.Scale(Dto.Scale);

    /// <summary>Gets the display text of the engine.</summary>
    public string EngineText => EnumText.Engine(Dto.Engine);

    /// <summary>Gets the comma-separated display text of the target platforms.</summary>
    public string PlatformsText => string.Join(", ", Dto.TargetPlatforms.Select(EnumText.PlatformName));

    /// <summary>Gets the local display text of the last modification time.</summary>
    public string ModifiedText => Dto.ModifiedUtc.ToLocalTime().ToString("MMM d, yyyy HH:mm");

    /// <summary>Gets a value indicating whether the project is archived.</summary>
    public bool IsArchived => Dto.IsArchived;
}
