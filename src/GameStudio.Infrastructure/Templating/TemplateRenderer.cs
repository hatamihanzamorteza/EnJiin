using System.Globalization;
using System.Text.RegularExpressions;
using GameStudio.Domain;

namespace GameStudio.Infrastructure;

/// <summary>
/// Renders markdown templates by replacing double-brace tokens with values
/// built from the domain aggregates.
/// </summary>
/// <remarks>
/// <para>
/// Token syntax is <c>{{TokenName}}</c>; whitespace inside the braces is
/// tolerated, for example <c>{{ TokenName }}</c>. Tokens without a matching
/// dictionary entry are left untouched so partially authored templates stay
/// renderable. Three or more consecutive blank lines in the rendered output
/// are collapsed into two.
/// </para>
/// <para>
/// Token names available to template authors, by aggregate:
/// </para>
/// <list type="bullet">
/// <item><b>Project</b> (all aggregates): <c>ProjectName</c>, <c>ProjectSlug</c>,
/// <c>Genre</c>, <c>Scale</c>, <c>Engine</c>, <c>Perspective</c>,
/// <c>Multiplayer</c>, <c>Complexity</c>, <c>VisualStyle</c>,
/// <c>Platforms</c> (comma and space joined), <c>TargetAudience</c>,
/// <c>TargetPerformance</c>, <c>CreatedDate</c> (yyyy-MM-dd of
/// <c>CreatedUtc</c>), <c>Date</c> (today, yyyy-MM-dd), <c>PackName</c>
/// ("Unknown" when no pack is selected).</item>
/// <item><b>Character</b> (plus <c>ProjectName</c>, <c>ProjectSlug</c>,
/// <c>Date</c>): <c>CharacterName</c>, <c>CharacterSlug</c>,
/// <c>CharacterRole</c>, <c>CharacterAge</c> ("Unspecified" when null),
/// <c>CharacterIsPlayable</c> ("playable" / "non-playable"),
/// <c>CharacterSummary</c> (may be empty).</item>
/// <item><b>Relationship</b> (plus <c>ProjectName</c>, <c>ProjectSlug</c>,
/// <c>Date</c>): <c>SourceCharacterName</c>, <c>TargetCharacterName</c>,
/// <c>SourceCharacterSlug</c>, <c>TargetCharacterSlug</c>,
/// <c>RelationshipType</c>, <c>RelationshipSentiment</c>,
/// <c>SourcePerspective</c>.</item>
/// <item><b>WorldEntry</b> (plus <c>ProjectName</c>, <c>ProjectSlug</c>,
/// <c>Date</c>): <c>EntryName</c>, <c>EntrySlug</c>, <c>EntrySummary</c>.</item>
/// <item><b>GameAsset</b> (plus <c>ProjectName</c>, <c>ProjectSlug</c>,
/// <c>Date</c>): <c>AssetName</c>, <c>AssetCategory</c>, <c>AssetStatus</c>,
/// <c>AssetDescription</c>, <c>AssetRequirements</c>, <c>AssetNotes</c>.</item>
/// </list>
/// </remarks>
internal static class TemplateRenderer
{
    private static readonly Regex TokenPattern = new(
        @"\{\{\s*(?<name>[^{}]+?)\s*\}\}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Four or more consecutive newlines (blank lines in between may carry
    // spaces or tabs) equal three or more blank lines; they collapse to two.
    private static readonly Regex ExcessBlankLinesPattern = new(
        @"(?:[ \t]*\r?\n){4,}",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Renders the template by replacing every known token with its value;
    /// unknown tokens are left untouched and runs of three or more blank
    /// lines are collapsed into two.
    /// </summary>
    /// <param name="template">The raw template text.</param>
    /// <param name="tokens">The token values keyed by name.</param>
    /// <returns>The rendered text.</returns>
    public static string Render(string template, IReadOnlyDictionary<string, string> tokens)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(tokens);

        string replaced = TokenPattern.Replace(
            template,
            match => tokens.TryGetValue(match.Groups["name"].Value, out string? value)
                ? value
                : match.Value);

        return ExcessBlankLinesPattern.Replace(replaced, "\n\n\n");
    }

    /// <summary>
    /// Builds the token set of a project, including the selected pack name.
    /// </summary>
    /// <param name="project">The project whose values are tokenized.</param>
    /// <param name="packName">The name of the selected template pack, or null when none matched.</param>
    /// <returns>The project tokens.</returns>
    public static IReadOnlyDictionary<string, string> BuildProjectTokens(GameProject project, string? packName)
    {
        ArgumentNullException.ThrowIfNull(project);

        Dictionary<string, string> tokens = new(StringComparer.Ordinal)
        {
            ["ProjectName"] = project.Name,
            ["ProjectSlug"] = project.Slug.Value,
            ["Genre"] = project.Genre.ToString(),
            ["Scale"] = project.Scale.ToString(),
            ["Engine"] = project.Engine.ToString(),
            ["Perspective"] = project.Perspective.ToString(),
            ["Multiplayer"] = project.Multiplayer.ToString(),
            ["Complexity"] = project.Complexity.ToString(),
            ["VisualStyle"] = project.VisualStyle.ToString(),
            ["Platforms"] = string.Join(", ", project.TargetPlatforms.Select(platform => platform.ToString())),
            ["TargetAudience"] = project.TargetAudience,
            ["TargetPerformance"] = project.TargetPerformance,
            ["CreatedDate"] = FormatDate(project.CreatedUtc),
            ["Date"] = Today(),
            ["PackName"] = string.IsNullOrWhiteSpace(packName) ? "Unknown" : packName,
        };

        return tokens;
    }

    /// <summary>
    /// Builds the token set of a character, including the project identity
    /// and the generation date.
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="character">The character whose values are tokenized.</param>
    /// <returns>The character tokens.</returns>
    public static IReadOnlyDictionary<string, string> BuildCharacterTokens(GameProject project, Character character)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(character);

        Dictionary<string, string> tokens = CreateAggregateBaseTokens(project);
        tokens["CharacterName"] = character.Name;
        tokens["CharacterSlug"] = character.Slug;
        tokens["CharacterRole"] = character.Role.ToString();
        tokens["CharacterAge"] = character.Age?.ToString(CultureInfo.InvariantCulture) ?? "Unspecified";
        tokens["CharacterIsPlayable"] = character.IsPlayableCharacter ? "playable" : "non-playable";
        tokens["CharacterSummary"] = character.Summary;

        return tokens;
    }

    /// <summary>
    /// Builds the token set of a directional relationship, including the
    /// project identity and the generation date.
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="relationship">The relationship whose values are tokenized.</param>
    /// <param name="source">The character whose perspective is described.</param>
    /// <param name="target">The character being related to.</param>
    /// <returns>The relationship tokens.</returns>
    public static IReadOnlyDictionary<string, string> BuildRelationshipTokens(
        GameProject project,
        CharacterRelationship relationship,
        Character source,
        Character target)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);

        Dictionary<string, string> tokens = CreateAggregateBaseTokens(project);
        tokens["SourceCharacterName"] = source.Name;
        tokens["TargetCharacterName"] = target.Name;
        tokens["SourceCharacterSlug"] = source.Slug;
        tokens["TargetCharacterSlug"] = target.Slug;
        tokens["RelationshipType"] = relationship.Type.ToString();
        tokens["RelationshipSentiment"] = relationship.Sentiment.ToString();
        tokens["SourcePerspective"] = relationship.SourcePerspective;

        return tokens;
    }

    /// <summary>
    /// Builds the token set of a world bible entry, including the project
    /// identity and the generation date.
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="entry">The world entry whose values are tokenized.</param>
    /// <returns>The world entry tokens.</returns>
    public static IReadOnlyDictionary<string, string> BuildWorldEntryTokens(GameProject project, WorldEntry entry)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(entry);

        Dictionary<string, string> tokens = CreateAggregateBaseTokens(project);
        tokens["EntryName"] = entry.Name;
        tokens["EntrySlug"] = entry.Slug;
        tokens["EntrySummary"] = entry.Summary;

        return tokens;
    }

    /// <summary>
    /// Builds the token set of a production asset, including the project
    /// identity and the generation date.
    /// </summary>
    /// <param name="project">The owning project.</param>
    /// <param name="asset">The asset whose values are tokenized.</param>
    /// <returns>The asset tokens.</returns>
    public static IReadOnlyDictionary<string, string> BuildAssetTokens(GameProject project, GameAsset asset)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(asset);

        Dictionary<string, string> tokens = CreateAggregateBaseTokens(project);
        tokens["AssetName"] = asset.Name;
        tokens["AssetCategory"] = asset.Category.ToString();
        tokens["AssetStatus"] = asset.Status.ToString();
        tokens["AssetDescription"] = asset.Description;
        tokens["AssetRequirements"] = asset.Requirements;
        tokens["AssetNotes"] = asset.Notes;

        return tokens;
    }

    // Aggregate templates embed the project identity and the generation date;
    // the full project token set is reserved for project-level templates.
    private static Dictionary<string, string> CreateAggregateBaseTokens(GameProject project)
    {
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ProjectName"] = project.Name,
            ["ProjectSlug"] = project.Slug.Value,
            ["Date"] = Today(),
        };
    }

    private static string Today()
    {
        return DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string FormatDate(DateTimeOffset value)
    {
        return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
}
