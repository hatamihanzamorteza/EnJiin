namespace GameStudio.Infrastructure;

/// <summary>
/// Configuration of the markdown templates directory. Binds from the
/// "Templates" configuration section.
/// </summary>
public sealed class TemplateOptions
{
    /// <summary>Gets the name of the configuration section these options bind from.</summary>
    public const string SectionName = "Templates";

    /// <summary>Gets or sets the root path of the template packs and markdown templates.</summary>
    public string RootPath { get; set; } = "templates";
}
