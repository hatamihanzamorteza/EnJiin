namespace GameStudio.Application;

/// <summary>
/// Provides access to the markdown template packs and the raw markdown
/// templates they reference. Implemented by the Infrastructure layer from
/// the configured templates directory.
/// </summary>
public interface ITemplateProvider
{
    /// <summary>
    /// Finds the template pack that best matches the specified selection.
    /// Packs with explicit genre or scale restrictions win over the wildcard
    /// fallback; null is returned when no pack matches at all.
    /// </summary>
    /// <param name="selection">The genre and scale to match against.</param>
    /// <returns>The matching template pack, or null when none matches.</returns>
    TemplatePack? FindPack(TemplateSelection selection);

    /// <summary>Lists all available template packs.</summary>
    /// <returns>The list of available template packs.</returns>
    IReadOnlyList<TemplatePack> ListPacks();

    /// <summary>
    /// Loads the raw markdown template with the specified identifier.
    /// </summary>
    /// <param name="templateId">The identifier of the template, for example "game/overview".</param>
    /// <returns>The raw markdown template content.</returns>
    /// <exception cref="TemplateException">No template with the identifier exists.</exception>
    string GetMarkdownTemplate(string templateId);
}
