namespace GameStudio.Infrastructure;

/// <summary>
/// Configuration of the markdown templates. Binds from the
/// "Templates" configuration section.
/// </summary>
public sealed class TemplateOptions
{
    /// <summary>Gets the name of the configuration section these options bind from.</summary>
    public const string SectionName = "Templates";

    /// <summary>
    /// Gets or sets the root of the application's template packs and
    /// markdown templates. Defaults to the <c>templates</c> folder next to
    /// the executable, which is versioned with the application and replaced
    /// by updates.
    /// </summary>
    public string RootPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "templates");

    /// <summary>
    /// Gets or sets the root of user-provided templates that override the
    /// shipped ones and survive application updates. Blank disables the
    /// user-template overlay.
    /// </summary>
    public string UserRootPath { get; set; } = string.Empty;
}
