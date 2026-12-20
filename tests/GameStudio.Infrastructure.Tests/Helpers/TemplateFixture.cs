using GameStudio.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Writes a minimal but complete template set (packs and markdown templates)
/// into a temporary templates root and builds template providers from it.
/// </summary>
internal sealed class TemplateFixture : IDisposable
{
    private readonly TempDirectory _root = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="TemplateFixture"/> class.
    /// </summary>
    /// <param name="includePacks">Whether the sample pack set is written; false yields a templates root with markdown templates but no packs.</param>
    public TemplateFixture(bool includePacks = true)
    {
        TemplatesDirectory = Path.Combine(_root.FullPath, "templates");
        PacksDirectory = Path.Combine(TemplatesDirectory, "packs");
        MarkdownDirectory = Path.Combine(TemplatesDirectory, "markdown");

        Directory.CreateDirectory(PacksDirectory);
        Directory.CreateDirectory(MarkdownDirectory);

        if (includePacks)
        {
            WritePack("base.json",
                """
                {
                  "id": "base",
                  "name": "Base",
                  "description": "The wildcard fallback pack.",
                  "match": {},
                  "files": [
                    { "path": "game/architecture.md", "template": "architecture" }
                  ]
                }
                """);

            WritePack("fantasy-rpg-aaa.json",
                """
                {
                  "id": "fantasy-rpg-aaa",
                  "name": "Fantasy RPG AAA",
                  "description": "Deep structure for AAA roleplaying productions.",
                  "match": { "genres": [ "Rpg" ], "scales": [ "Aaa" ] },
                  "files": [
                    { "path": "game/architecture.md", "template": "architecture" },
                    { "path": "game/gameplay_rules.md", "template": "gameplay_rules" },
                    { "path": "game/art_direction.md", "template": "art_direction" },
                    { "path": "game/character_template.md", "template": "character_template" }
                  ]
                }
                """);

            WritePack("genre-only.json",
                """
                {
                  "id": "genre-only",
                  "name": "Genre Only",
                  "match": { "genres": [ "Strategy" ] },
                  "files": [
                    { "path": "game/architecture.md", "template": "architecture" }
                  ]
                }
                """);

            WritePack("scale-only.json",
                """
                {
                  "id": "scale-only",
                  "name": "Scale Only",
                  "match": { "scales": [ "Medium" ] },
                  "files": [
                    { "path": "game/architecture.md", "template": "architecture" }
                  ]
                }
                """);
        }

        WriteMarkdownTemplates();
    }

    /// <summary>Gets the absolute path of the templates root.</summary>
    public string TemplatesDirectory { get; }

    /// <summary>Gets the absolute path of the packs directory.</summary>
    public string PacksDirectory { get; }

    /// <summary>Gets the absolute path of the markdown directory.</summary>
    public string MarkdownDirectory { get; }

    /// <summary>Creates a template provider over the fixture root.</summary>
    /// <returns>The template provider.</returns>
    public TemplateProvider CreateProvider()
    {
        return new TemplateProvider(
            Options.Create(new TemplateOptions { RootPath = TemplatesDirectory }),
            NullLogger<TemplateProvider>.Instance);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _root.Dispose();
    }

    private void WritePack(string fileName, string json)
    {
        File.WriteAllText(Path.Combine(PacksDirectory, fileName), json);
    }

    private void WriteMarkdownTemplates()
    {
        Dictionary<string, string> templates = new(StringComparer.Ordinal)
        {
            ["project_readme"] = "# {{ProjectName}}\n\n- Genre: {{Genre}}\n- Scale: {{Scale}}\n- Engine: {{Engine}}\n- Pack: {{PackName}}\n- Platforms: {{Platforms}}\n- Created: {{CreatedDate}}\n- Generated: {{Date}}\n",
            ["folder_readme"] = "# {{FolderName}}\n\n{{FolderPurpose}}\n",
            ["architecture"] = "# {{ProjectName}} — architecture\n\nGenre: {{Genre}}\nScale: {{Scale}}\n",
            ["gameplay_rules"] = "# {{ProjectName}} — gameplay rules\n\nGenre: {{Genre}}\nMultiplayer: {{Multiplayer}}\nPerspective: {{Perspective}}\n",
            ["art_direction"] = "# {{ProjectName}} — art direction\n\nStyle: {{VisualStyle}}\nAudience: {{TargetAudience}}\n",
            ["character_template"] = "# {{ProjectName}} — character template\n\nCharacter: {{CharacterName}}\n",
            ["character_identity"] = "# {{CharacterName}}\n\n- Slug: {{CharacterSlug}}\n- Role: {{CharacterRole}}\n- Age: {{CharacterAge}}\n- Playable: {{CharacterIsPlayable}}\n- Summary: {{CharacterSummary}}\n- Project: {{ProjectName}}\n",
            ["character_personality"] = "# {{CharacterName}} — personality\n\nRole: {{CharacterRole}}. Summary: {{CharacterSummary}}\n",
            ["character_history"] = "# {{CharacterName}} — history\n\n{{CharacterSummary}}\n",
            ["character_appearance"] = "# {{CharacterName}} — appearance\n\nAge: {{CharacterAge}}\n",
            ["character_abilities"] = "# {{CharacterName}} — abilities\n\nPlayable: {{CharacterIsPlayable}}\n",
            ["character_gameplay_role"] = "# {{CharacterName}} — gameplay role\n\nRole: {{CharacterRole}} in {{ProjectName}}\n",
            ["relationship"] = "# {{SourceCharacterName}} → {{TargetCharacterName}}\n\n- Type: {{RelationshipType}}\n- Sentiment: {{RelationshipSentiment}}\n\n{{SourcePerspective}}\n",
            ["world_entry"] = "# {{EntryName}}\n\n- Slug: {{EntrySlug}}\n\n{{EntrySummary}}\n",
            ["asset"] = "# {{AssetName}}\n\n- Category: {{AssetCategory}}\n- Status: {{AssetStatus}}\n\n{{AssetDescription}}\n\nProject: {{ProjectName}}\n",
        };

        foreach ((string templateId, string content) in templates)
        {
            File.WriteAllText(Path.Combine(MarkdownDirectory, templateId + ".md"), content);
        }
    }
}
