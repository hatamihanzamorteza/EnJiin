using System.Text.Json;
using GameStudio.Components.Model;

namespace GameStudio.Components.Catalog;

/// <summary>
/// The published component catalog. Downloaded from the feed, verified
/// against its detached signature before parsing, and the single source
/// of what can be acquired. Anything not in the catalog cannot be
/// installed by the application.
/// </summary>
public sealed class ComponentCatalog
{
    /// <summary>The current catalog schema version.</summary>
    public const int CurrentSchemaVersion = 2;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Gets the catalog schema version.</summary>
    public int SchemaVersion { get; }

    /// <summary>
    /// Gets the sequence number: a monotonically increasing counter
    /// that orders catalogs (higher is newer). Schema-1 documents carry
    /// no sequence and count as 0, so they always lose a refresh
    /// comparison against a sequenced catalog.
    /// </summary>
    public long Sequence { get; }

    /// <summary>Gets the UTC moment the catalog was generated, when stated.</summary>
    public DateTimeOffset? GeneratedUtc { get; }

    /// <summary>
    /// Gets the UTC moment after which an online catalog counts as
    /// stale and must not replace a baseline; null means no expiry.
    /// The embedded baseline never expires.
    /// </summary>
    public DateTimeOffset? ExpiresUtc { get; }

    /// <summary>
    /// Gets a value indicating whether this is a development baseline:
    /// built without the production signing key, accepted only in
    /// Debug builds or through machine policy.
    /// </summary>
    public bool Development { get; }

    /// <summary>Gets the cataloged components.</summary>
    public IReadOnlyList<CatalogEntry> Entries { get; }

    private ComponentCatalog(
        int schemaVersion,
        long sequence,
        DateTimeOffset? generatedUtc,
        DateTimeOffset? expiresUtc,
        bool development,
        IReadOnlyList<CatalogEntry> entries)
    {
        SchemaVersion = schemaVersion;
        Sequence = sequence;
        GeneratedUtc = generatedUtc;
        ExpiresUtc = expiresUtc;
        Development = development;
        Entries = entries;
    }

    /// <summary>
    /// Finds an entry by component identifier.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <returns>The entry, or null when the component is not cataloged.</returns>
    public CatalogEntry? Find(ComponentId id)
    {
        return Entries.FirstOrDefault(entry => entry.Id == id);
    }

    /// <summary>
    /// Parses a catalog document. Structural validation happens here so
    /// that a tampered or hand-edited catalog fails before anything is
    /// downloaded from it.
    /// </summary>
    /// <param name="json">The catalog JSON.</param>
    /// <returns>The parsed catalog.</returns>
    /// <exception cref="InvalidCatalogException">The document is malformed.</exception>
    public static ComponentCatalog Parse(string json)
    {
        CatalogDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<CatalogDto>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidCatalogException("The catalog is not valid JSON.", ex);
        }

        if (dto is null)
        {
            throw new InvalidCatalogException("The catalog is empty.");
        }

        if (dto.SchemaVersion != CurrentSchemaVersion && dto.SchemaVersion != 1)
        {
            throw new InvalidCatalogException(
                $"The catalog uses schema version {dto.SchemaVersion}; this build understands {CurrentSchemaVersion}.");
        }

        if (dto.Components is null)
        {
            throw new InvalidCatalogException("The catalog has no components array.");
        }

        if (dto.Sequence is < 0)
        {
            throw new InvalidCatalogException("The catalog sequence must not be negative.");
        }

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<CatalogEntry>(dto.Components.Count);

        foreach (var component in dto.Components)
        {
            if (!ComponentId.TryParse(component.Id, out var id))
            {
                throw new InvalidCatalogException($"Catalog component id '{component.Id}' is invalid.");
            }

            if (!seenIds.Add(id.Value))
            {
                throw new InvalidCatalogException($"Component '{id}' appears twice in the catalog.");
            }

            if (!Enum.TryParse<ComponentKind>(component.Kind, ignoreCase: true, out var kind))
            {
                throw new InvalidCatalogException($"Component '{id}' has unknown kind '{component.Kind}'.");
            }

            if (component.Versions is null || component.Versions.Count == 0)
            {
                throw new InvalidCatalogException($"Component '{id}' has no versions.");
            }

            var seenVersions = new HashSet<string>(StringComparer.Ordinal);
            var versions = new List<CatalogVersion>(component.Versions.Count);

            foreach (var version in component.Versions)
            {
                if (!ComponentVersion.TryParse(version.Version, out var parsedVersion))
                {
                    throw new InvalidCatalogException($"Component '{id}' has invalid version '{version.Version}'.");
                }

                if (!seenVersions.Add(parsedVersion.ToString()!))
                {
                    throw new InvalidCatalogException($"Component '{id}' lists version {parsedVersion} twice.");
                }

                versions.Add(ParseVersion(id, parsedVersion, version));
            }

            versions.Sort((left, right) => right.Version.CompareTo(left.Version));

            entries.Add(new CatalogEntry(
                id,
                kind,
                component.Description ?? string.Empty,
                versions));
        }

        return new ComponentCatalog(
            dto.SchemaVersion,
            dto.Sequence ?? 0,
            dto.GeneratedUtc,
            dto.ExpiresUtc,
            dto.Development == true,
            entries);
    }

    private static CatalogVersion ParseVersion(ComponentId id, ComponentVersion version, VersionDto dto)
    {
        if (dto.Artefacts is null || dto.Artefacts.Count == 0)
        {
            throw new InvalidCatalogException($"Component '{id}' version {version} has no artefacts.");
        }

        var artefacts = new List<CatalogArtefact>(dto.Artefacts.Count);
        var seenRids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var artefact in dto.Artefacts)
        {
            if (string.IsNullOrWhiteSpace(artefact.RuntimeId)
                || string.IsNullOrWhiteSpace(artefact.Url)
                || !Uri.TryCreate(artefact.Url, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                || string.IsNullOrWhiteSpace(artefact.Sha256)
                || artefact.Sha256!.Length != 64
                || !artefact.Sha256.All(IsHexDigit)
                || artefact.Size <= 0
                || string.IsNullOrWhiteSpace(artefact.EntryPoint))
            {
                throw new InvalidCatalogException(
                    $"Component '{id}' version {version} has a malformed artefact for '{artefact.RuntimeId}'.");
            }

            var archiveType = artefact.ArchiveType?.ToLowerInvariant() switch
            {
                "zip" => ArchiveType.Zip,
                "tar.gz" or "targz" => ArchiveType.TarGz,
                "raw" => ArchiveType.Raw,
                _ => throw new InvalidCatalogException(
                    $"Component '{id}' version {version} has unknown archive type '{artefact.ArchiveType}'."),
            };

            if (!seenRids.Add(artefact.RuntimeId!))
            {
                throw new InvalidCatalogException(
                    $"Component '{id}' version {version} lists runtime '{artefact.RuntimeId}' twice.");
            }

            var mirrors = artefact.Mirrors ?? [];
            foreach (var mirror in mirrors)
            {
                if (!Uri.TryCreate(mirror, UriKind.Absolute, out var mirrorUri)
                    || (mirrorUri.Scheme != Uri.UriSchemeHttp && mirrorUri.Scheme != Uri.UriSchemeHttps))
                {
                    throw new InvalidCatalogException(
                        $"Component '{id}' version {version} has a malformed mirror URL.");
                }
            }

            artefacts.Add(new CatalogArtefact(
                artefact.RuntimeId!,
                artefact.Url!,
                mirrors,
                artefact.Sha256!.ToLowerInvariant(),
                artefact.Size,
                archiveType,
                artefact.EntryPoint!));
        }

        var detect = new Dictionary<string, DetectRule>(StringComparer.Ordinal);
        if (dto.Detect is not null)
        {
            foreach (var (operatingSystem, rule) in dto.Detect)
            {
                if (operatingSystem is not ("windows" or "linux" or "osx"))
                {
                    throw new InvalidCatalogException(
                        $"Component '{id}' version {version} has a detect rule for unknown OS '{operatingSystem}'.");
                }

                if (string.IsNullOrWhiteSpace(rule?.ExecutableName)
                    || string.IsNullOrWhiteSpace(rule.VersionPattern)
                    || rule.VersionArguments is null)
                {
                    throw new InvalidCatalogException(
                        $"Component '{id}' version {version} has a malformed {operatingSystem} detect rule.");
                }

                var regex = new DetectRule(
                    rule.ExecutableName!,
                    rule.PathCandidates ?? [],
                    rule.VersionArguments,
                    rule.VersionPattern,
                    rule.EnvironmentVariables);

                if (regex.CompileVersionRegex() is null)
                {
                    throw new InvalidCatalogException(
                        $"Component '{id}' version {version} has an invalid version pattern in its {operatingSystem} detect rule.");
                }

                detect[operatingSystem] = regex;
            }
        }

        HealthCheck? healthCheck = null;
        if (dto.HealthCheck is { } check)
        {
            if (string.IsNullOrWhiteSpace(check.Path) || check.Arguments is null)
            {
                throw new InvalidCatalogException(
                    $"Component '{id}' version {version} has a malformed health check.");
            }

            healthCheck = new HealthCheck(check.Path, check.Arguments);
        }

        return new CatalogVersion(
            version,
            dto.Licence ?? string.Empty,
            artefacts,
            detect,
            healthCheck);
    }

    private static bool IsHexDigit(char c)
    {
        return c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F';
    }

    private sealed class CatalogDto
    {
        public int SchemaVersion { get; set; }

        public long? Sequence { get; set; }

        public DateTimeOffset? GeneratedUtc { get; set; }

        public DateTimeOffset? ExpiresUtc { get; set; }

        public bool? Development { get; set; }

        public List<ComponentDto>? Components { get; set; }
    }

    private sealed class ComponentDto
    {
        public string Id { get; set; } = string.Empty;

        public string Kind { get; set; } = string.Empty;

        public string? Description { get; set; }

        public List<VersionDto>? Versions { get; set; }
    }

    private sealed class VersionDto
    {
        public string Version { get; set; } = string.Empty;

        public string? Licence { get; set; }

        public List<ArtefactDto>? Artefacts { get; set; }

        public Dictionary<string, DetectRuleDto?>? Detect { get; set; }

        public HealthCheckDto? HealthCheck { get; set; }
    }

    private sealed class ArtefactDto
    {
        public string? RuntimeId { get; set; }

        public string? Url { get; set; }

        public List<string>? Mirrors { get; set; }

        public string? Sha256 { get; set; }

        public long Size { get; set; }

        public string? ArchiveType { get; set; }

        public string? EntryPoint { get; set; }
    }

    private sealed class DetectRuleDto
    {
        public string? ExecutableName { get; set; }

        public List<string>? PathCandidates { get; set; }

        public List<string>? VersionArguments { get; set; }

        public string? VersionPattern { get; set; }

        public List<string>? EnvironmentVariables { get; set; }
    }

    private sealed class HealthCheckDto
    {
        public string? Path { get; set; }

        public List<string>? Arguments { get; set; }
    }
}

/// <summary>
/// Thrown when a catalog document fails validation.
/// </summary>
public sealed class InvalidCatalogException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The validation error.</param>
    public InvalidCatalogException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the exception with a cause.</summary>
    /// <param name="message">The validation error.</param>
    /// <param name="inner">The underlying parse failure.</param>
    public InvalidCatalogException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
