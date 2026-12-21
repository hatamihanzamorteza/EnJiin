using System.Text.Json;
using GameStudio.Components.Model;

namespace GameStudio.Components.Manifest;

/// <summary>
/// One requirement from the application's embedded manifest: the
/// component the build depends on and the versions it accepts.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Kind">The component kind.</param>
/// <param name="Range">The accepted version range.</param>
/// <param name="Required">True when the application cannot run without the component.</param>
/// <param name="Description">A human-readable summary shown in the first-run wizard and dialogs.</param>
public sealed record ComponentRequirement(
    ComponentId Id,
    ComponentKind Kind,
    VersionRange Range,
    bool Required,
    string Description)
{
    /// <summary>Converts the requirement to its JSON-friendly shape.</summary>
    /// <returns>The DTO.</returns>
    internal RequirementDto ToDto()
    {
        return new RequirementDto
        {
            Id = Id.Value,
            Kind = Kind.ToString().ToLowerInvariant(),
            Range = Range.ToString(),
            Required = Required,
            Description = Description,
        };
    }
}

// The DTOs live in ManifestDtos.cs.

/// <summary>
/// The embedded requirements manifest: what this build of the application
/// needs on the machine. Shipped inside the app (never downloaded), with a
/// schema version so future builds can evolve the format. The manifest is
/// the input of component reconciliation at startup.
/// </summary>
public sealed class RequirementsManifest
{
    /// <summary>The current manifest schema version.</summary>
    public const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Gets the manifest schema version.</summary>
    public int SchemaVersion { get; }

    /// <summary>Gets the required components, in declaration order.</summary>
    public IReadOnlyList<ComponentRequirement> Requirements { get; }

    private RequirementsManifest(int schemaVersion, IReadOnlyList<ComponentRequirement> requirements)
    {
        SchemaVersion = schemaVersion;
        Requirements = requirements;
    }

    /// <summary>
    /// Creates a manifest in the current schema.
    /// </summary>
    /// <param name="requirements">The requirements.</param>
    /// <returns>The manifest.</returns>
    public static RequirementsManifest Create(params ComponentRequirement[] requirements)
    {
        return new RequirementsManifest(CurrentSchemaVersion, requirements);
    }

    /// <summary>
    /// Parses a manifest document.
    /// </summary>
    /// <param name="json">The manifest JSON.</param>
    /// <returns>The parsed manifest.</returns>
    /// <exception cref="InvalidManifestException">The document is malformed.</exception>
    public static RequirementsManifest Parse(string json)
    {
        ManifestDto? dto;
        try
        {
            dto = JsonSerializer.Deserialize<ManifestDto>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new InvalidManifestException("The requirements manifest is not valid JSON.", ex);
        }

        if (dto is null)
        {
            throw new InvalidManifestException("The requirements manifest is empty.");
        }

        if (dto.SchemaVersion != CurrentSchemaVersion)
        {
            throw new InvalidManifestException(
                $"The requirements manifest uses schema version {dto.SchemaVersion}; this build understands {CurrentSchemaVersion}.");
        }

        if (dto.Requirements is null || dto.Requirements.Count == 0)
        {
            throw new InvalidManifestException("The requirements manifest declares no requirements.");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var requirements = new List<ComponentRequirement>(dto.Requirements.Count);
        foreach (var requirement in dto.Requirements)
        {
            if (!ComponentId.TryParse(requirement.Id, out var id))
            {
                throw new InvalidManifestException($"Requirement id '{requirement.Id}' is invalid.");
            }

            if (!seen.Add(id.Value))
            {
                throw new InvalidManifestException($"Requirement '{id}' is declared twice.");
            }

            if (!Enum.TryParse<ComponentKind>(requirement.Kind, ignoreCase: true, out var kind))
            {
                throw new InvalidManifestException($"Requirement '{id}' has unknown kind '{requirement.Kind}'.");
            }

            VersionRange range;
            try
            {
                range = VersionRange.Parse(requirement.Range);
            }
            catch (ArgumentException ex)
            {
                throw new InvalidManifestException($"Requirement '{id}' has an invalid range '{requirement.Range}'.", ex);
            }

            requirements.Add(new ComponentRequirement(
                id,
                kind,
                range,
                requirement.Required,
                requirement.Description ?? string.Empty));
        }

        return new RequirementsManifest(dto.SchemaVersion, requirements);
    }

    /// <summary>
    /// Serializes the manifest to JSON.
    /// </summary>
    /// <returns>The manifest document.</returns>
    public string ToJson()
    {
        var dto = new ManifestDto
        {
            SchemaVersion = SchemaVersion,
            Requirements = Requirements.Select(requirement => requirement.ToDto()).ToList(),
        };

        return JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true });
    }
}

/// <summary>
/// Thrown when a requirements manifest fails validation.
/// </summary>
public sealed class InvalidManifestException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="message">The validation error.</param>
    public InvalidManifestException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes the exception with a cause.</summary>
    /// <param name="message">The validation error.</param>
    /// <param name="inner">The underlying parse failure.</param>
    public InvalidManifestException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
