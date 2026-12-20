using System.Text.RegularExpressions;
using GameStudio.Application;
using GameStudio.Domain;
using GameStudio.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GameStudio.TemplateValidator;

/// <summary>
/// Command-line validator for the template repository. Checks that every
/// template pack loads, references resolvable markdown templates, that the
/// required standard templates exist and that templates only use known
/// tokens. Exits with 0 when valid and 1 otherwise.
/// </summary>
public static class Program
{
    private const string MarkdownFolder = "markdown";

    // The token catalogue understood by the template renderer (see the
    // TemplateRenderer documentation for the authoritative list).
    private static readonly string[] KnownTokens =
    [
        // project tokens (available to every aggregate template)
        "ProjectName", "ProjectSlug", "Genre", "Scale", "Engine", "Perspective",
        "Multiplayer", "Complexity", "VisualStyle", "Platforms", "TargetAudience",
        "TargetPerformance", "CreatedDate", "Date", "PackName",
        // character tokens
        "CharacterName", "CharacterSlug", "CharacterRole", "CharacterAge",
        "CharacterIsPlayable", "CharacterSummary",
        // relationship tokens
        "SourceCharacterName", "TargetCharacterName", "SourceCharacterSlug",
        "TargetCharacterSlug", "RelationshipType", "RelationshipSentiment",
        "SourcePerspective",
        // world entry tokens
        "EntryName", "EntrySlug", "EntrySummary",
        // asset tokens
        "AssetName", "AssetCategory", "AssetStatus", "AssetDescription",
        "AssetRequirements", "AssetNotes",
        // folder readme tokens (injected by the documentation generator)
        "FolderName", "FolderPurpose",
    ];

    // Templates the documentation generator depends on at run time.
    private static readonly string[] RequiredTemplates =
    [
        "project_readme",
        "folder_readme",
        "character_identity",
        "character_personality",
        "character_history",
        "character_appearance",
        "character_abilities",
        "character_gameplay_role",
        "relationship",
        "world_entry",
        "asset",
    ];

    private static readonly Regex TokenPattern = new(@"\{\{\s*([A-Za-z]+)\s*\}\}", RegexOptions.Compiled);

    public static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : "templates";
        Console.WriteLine($"Validating templates in '{root}'");

        if (!Directory.Exists(root))
        {
            Console.WriteLine($"ERROR: templates root '{root}' does not exist.");
            return 1;
        }

        var provider = new TemplateProvider(
            Options.Create(new TemplateOptions { RootPath = root }),
            NullLogger<TemplateProvider>.Instance);

        var errors = new List<string>();
        var checkedTemplates = new SortedSet<string>(StringComparer.Ordinal);

        ValidatePacks(provider, errors, checkedTemplates);
        ValidateRequiredTemplates(provider, errors, checkedTemplates);
        ValidateTokensInMarkdownFiles(root, errors);

        Console.WriteLine();
        if (errors.Count == 0)
        {
            Console.WriteLine("Templates OK: packs and markdown templates are consistent.");
            return 0;
        }

        foreach (string error in errors)
        {
            Console.WriteLine($"ERROR: {error}");
        }

        Console.WriteLine();
        Console.WriteLine($"{errors.Count} error(s) found.");
        return 1;
    }

    private static void ValidatePacks(ITemplateProvider provider, List<string> errors, ISet<string> checkedTemplates)
    {
        IReadOnlyList<TemplatePack> packs;
        try
        {
            packs = provider.ListPacks();
        }
        catch (TemplateException ex)
        {
            errors.Add($"packs failed to load: {ex.Message}");
            return;
        }

        if (packs.Count == 0)
        {
            errors.Add("no template packs found under 'packs'.");
            return;
        }

        foreach (TemplatePack pack in packs)
        {
            if (string.IsNullOrWhiteSpace(pack.Id))
            {
                errors.Add($"pack '{pack.Name}' has an empty id.");
            }

            if (pack.Files.Count == 0)
            {
                errors.Add($"pack '{pack.Id}' lists no files.");
            }

            foreach (PackFile file in pack.Files)
            {
                if (string.IsNullOrWhiteSpace(file.Path) || string.IsNullOrWhiteSpace(file.Template))
                {
                    errors.Add($"pack '{pack.Id}' has a file entry with an empty path or template.");
                    continue;
                }

                try
                {
                    provider.GetMarkdownTemplate(file.Template);
                    checkedTemplates.Add(file.Template);
                }
                catch (TemplateException ex)
                {
                    errors.Add($"pack '{pack.Id}' references template '{file.Template}': {ex.Message}");
                }
            }

            Console.WriteLine($"  pack '{pack.Id}' ({pack.Files.Count} file(s)) checked.");
        }

        if (provider.FindPack(new TemplateSelection(GameGenre.Other, GameScale.SmallIndie)) is null)
        {
            errors.Add("no wildcard or 'base' fallback pack is reachable for unmatched selections.");
        }
    }

    private static void ValidateRequiredTemplates(ITemplateProvider provider, List<string> errors, ISet<string> checkedTemplates)
    {
        foreach (string templateId in RequiredTemplates)
        {
            if (checkedTemplates.Contains(templateId))
            {
                continue;
            }

            try
            {
                provider.GetMarkdownTemplate(templateId);
            }
            catch (TemplateException ex)
            {
                errors.Add($"required template '{templateId}' is missing: {ex.Message}");
            }
        }
    }

    private static void ValidateTokensInMarkdownFiles(string root, List<string> errors)
    {
        string markdownRoot = Path.Combine(root, MarkdownFolder);
        if (!Directory.Exists(markdownRoot))
        {
            errors.Add($"markdown templates folder '{MarkdownFolder}' does not exist.");
            return;
        }

        var known = new HashSet<string>(KnownTokens, StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(markdownRoot, "*.md", SearchOption.AllDirectories))
        {
            string templateId = Path.GetFileNameWithoutExtension(file);
            string content = File.ReadAllText(file);
            foreach (Match match in TokenPattern.Matches(content))
            {
                string token = match.Groups[1].Value;
                if (!known.Contains(token))
                {
                    errors.Add($"template '{templateId}' uses unknown token '{{{{{token}}}}}'.");
                }
            }
        }
    }
}
