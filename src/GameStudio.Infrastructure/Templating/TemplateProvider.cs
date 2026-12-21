using System.Text.Json;
using GameStudio.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GameStudio.Infrastructure;

/// <summary>
/// Loads the markdown template packs from the configured templates directory
/// and hands out the raw markdown templates they reference.
/// </summary>
/// <remarks>
/// <para>
/// Layout: pack definitions live in <c>{root}/packs/*.json</c>, markdown
/// templates in <c>{root}/markdown/{templateId}.md</c>. Pack JSON uses
/// camelCase property names and binds to the <see cref="TemplatePack"/>
/// records; null or omitted genre and scale lists act as wildcards.
/// </para>
/// <para>
/// Packs are re-read from disk on every call. The trade-off: parsing a
/// handful of small JSON files on each lookup costs microseconds, while
/// template authors get pack edits picked up without restarting the
/// application. Markdown file contents are never cached for the same reason.
/// </para>
/// </remarks>
public sealed class TemplateProvider : ITemplateProvider
{
    private const string FallbackPackId = "base";
    private const string PacksFolderName = "packs";
    private const string MarkdownFolderName = "markdown";
    private const string PackFileSearchPattern = "*.json";
    private const string MarkdownFileExtension = ".md";

    // Genres carry more selection signal than scales: a genre+scale match
    // outranks a genre-only match, which outranks a scale-only match.
    private const int GenreMatchScore = 2;
    private const int ScaleMatchScore = 1;

    private static readonly JsonSerializerOptions PackJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly IOptions<TemplateOptions> _options;
    private readonly ILogger<TemplateProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TemplateProvider"/> class.
    /// </summary>
    /// <param name="options">The templates configuration.</param>
    /// <param name="logger">The service logger.</param>
    public TemplateProvider(IOptions<TemplateOptions> options, ILogger<TemplateProvider> logger)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public TemplatePack? FindPack(TemplateSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selection);

        List<TemplatePack> packs = LoadPacks();
        if (packs.Count == 0)
        {
            return null;
        }

        string genreName = selection.Genre.ToString();
        string scaleName = selection.Scale.ToString();

        TemplatePack? best = null;
        int bestScore = int.MinValue;
        int bestConstraintCount = int.MinValue;

        foreach (TemplatePack pack in packs)
        {
            PackMatch match = pack.Match ?? new PackMatch(null, null);

            bool genreConstrained = match.Genres is { Count: > 0 };
            bool scaleConstrained = match.Scales is { Count: > 0 };

            bool genreMatches = !genreConstrained || ContainsOrdinalIgnoreCase(match.Genres!, genreName);
            bool scaleMatches = !scaleConstrained || ContainsOrdinalIgnoreCase(match.Scales!, scaleName);

            if (!genreMatches || !scaleMatches)
            {
                continue;
            }

            int score = (genreConstrained ? GenreMatchScore : 0) + (scaleConstrained ? ScaleMatchScore : 0);
            int constraintCount = (genreConstrained ? 1 : 0) + (scaleConstrained ? 1 : 0);

            bool outranks = score > bestScore
                || (score == bestScore && constraintCount > bestConstraintCount)
                || (score == bestScore
                    && constraintCount == bestConstraintCount
                    && best is not null
                    && string.CompareOrdinal(pack.Id, best.Id) < 0);

            if (outranks)
            {
                best = pack;
                bestScore = score;
                bestConstraintCount = constraintCount;
            }
        }

        if (best is not null)
        {
            _logger.LogDebug(
                "Selected template pack {PackId} for genre {Genre} and scale {Scale}.",
                best.Id,
                genreName,
                scaleName);

            return best;
        }

        TemplatePack? fallback = packs.FirstOrDefault(pack =>
            string.Equals(pack.Id, FallbackPackId, StringComparison.OrdinalIgnoreCase));

        if (fallback is null)
        {
            _logger.LogWarning(
                "No template pack matched genre {Genre} and scale {Scale} and no '{FallbackPackId}' pack exists.",
                genreName,
                scaleName,
                FallbackPackId);
        }

        return fallback;
    }

    /// <inheritdoc />
    public IReadOnlyList<TemplatePack> ListPacks()
    {
        List<TemplatePack> packs = LoadPacks()
            .OrderBy(pack => pack.Id, StringComparer.Ordinal)
            .ToList();

        return packs;
    }

    /// <inheritdoc />
    public string GetMarkdownTemplate(string templateId)
    {
        if (string.IsNullOrWhiteSpace(templateId))
        {
            throw new TemplateException("A template id is required.");
        }

        if (templateId == ".." || templateId.Contains('/') || templateId.Contains('\\'))
        {
            throw new TemplateException(
                $"The template id '{templateId}' is invalid; ids must be plain file names without path separators.");
        }

        // User templates override the shipped ones so a workspace's
        // documentation skeleton can survive application updates.
        string? userRoot = GetUserRootOrNull();
        if (userRoot is not null)
        {
            string userPath = Path.Combine(userRoot, MarkdownFolderName, templateId + MarkdownFileExtension);
            if (File.Exists(userPath))
            {
                return File.ReadAllText(userPath);
            }
        }

        string root = Path.GetFullPath(_options.Value.RootPath);
        string path = Path.Combine(root, MarkdownFolderName, templateId + MarkdownFileExtension);

        if (!File.Exists(path))
        {
            throw new TemplateException($"The markdown template '{templateId}' does not exist at '{path}'.");
        }

        string content = File.ReadAllText(path);

        _logger.LogDebug("Loaded markdown template {TemplateId}.", templateId);

        return content;
    }

    private static bool ContainsOrdinalIgnoreCase(IReadOnlyList<string> values, string candidate)
    {
        return values.Any(value => string.Equals(value, candidate, StringComparison.OrdinalIgnoreCase));
    }

    private List<TemplatePack> LoadPacks()
    {
        List<TemplatePack> packs = LoadPacksFrom(Path.GetFullPath(_options.Value.RootPath), "application");

        string? userRoot = GetUserRootOrNull();
        if (userRoot is not null)
        {
            foreach (TemplatePack userPack in LoadPacksFrom(userRoot, "user"))
            {
                packs.RemoveAll(existing =>
                    string.Equals(existing.Id, userPack.Id, StringComparison.Ordinal));
                packs.Add(userPack);
            }
        }

        return packs;
    }

    private string? GetUserRootOrNull()
    {
        string userRoot = _options.Value.UserRootPath;
        return string.IsNullOrWhiteSpace(userRoot) ? null : Path.GetFullPath(userRoot);
    }

    private List<TemplatePack> LoadPacksFrom(string root, string origin)
    {
        string packsDirectory = Path.Combine(root, PacksFolderName);

        List<TemplatePack> packs = [];

        if (!Directory.Exists(packsDirectory))
        {
            if (origin == "application")
            {
                _logger.LogWarning(
                    "The template packs directory {PacksDirectory} does not exist; no template packs are available.",
                    packsDirectory);
            }

            return packs;
        }

        foreach (string file in Directory.EnumerateFiles(packsDirectory, PackFileSearchPattern)
            .OrderBy(path => path, StringComparer.Ordinal))
        {
            TemplatePack pack = LoadPack(file);

            if (packs.Any(existing => string.Equals(existing.Id, pack.Id, StringComparison.Ordinal)))
            {
                throw new TemplateException(
                    $"The template pack id '{pack.Id}' of '{file}' is already used by another pack.");
            }

            packs.Add(pack);
        }

        _logger.LogDebug(
            "Loaded {PackCount} {Origin} template packs from {PacksDirectory}.",
            packs.Count,
            origin,
            packsDirectory);

        return packs;
    }

    private TemplatePack LoadPack(string file)
    {
        TemplatePack pack;

        try
        {
            string json = File.ReadAllText(file);

            pack = JsonSerializer.Deserialize<TemplatePack>(json, PackJsonOptions)
                ?? throw new TemplateException($"The template pack file '{file}' contains no pack.");
        }
        catch (JsonException ex)
        {
            throw new TemplateException($"The template pack file '{file}' is not valid JSON: {ex.Message}", ex);
        }

        if (string.IsNullOrWhiteSpace(pack.Id))
        {
            throw new TemplateException($"The template pack in '{file}' has no id.");
        }

        if (string.IsNullOrWhiteSpace(pack.Name))
        {
            throw new TemplateException($"The template pack '{pack.Id}' in '{file}' has no name.");
        }

        if (pack.Files is null)
        {
            throw new TemplateException($"The template pack '{pack.Id}' in '{file}' has no files list.");
        }

        foreach (PackFile packFile in pack.Files)
        {
            EnsureSafePackFilePath(pack.Id, packFile.Path);

            if (string.IsNullOrWhiteSpace(packFile.Template))
            {
                throw new TemplateException(
                    $"The file '{packFile.Path}' of template pack '{pack.Id}' references an empty template id.");
            }
        }

        return pack;
    }

    private static void EnsureSafePackFilePath(string packId, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new TemplateException($"The template pack '{packId}' contains a file with an empty path.");
        }

        // Pack paths always use forward slashes; backslashes are normalized
        // so the traversal check holds on every platform.
        string normalized = path.Replace('\\', '/');

        if (Path.IsPathRooted(normalized) || normalized.StartsWith("/", StringComparison.Ordinal))
        {
            throw new TemplateException(
                $"The template pack '{packId}' contains the rooted file path '{path}'; pack paths must be relative to the ProjectDocumentation directory.");
        }

        foreach (string segment in normalized.Split('/'))
        {
            if (segment == "..")
            {
                throw new TemplateException(
                    $"The template pack '{packId}' contains the file path '{path}' escaping the workspace with '..'.");
            }
        }
    }
}
