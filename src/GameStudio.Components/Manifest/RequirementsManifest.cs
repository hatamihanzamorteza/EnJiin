using System.Text.Json;
using GameStudio.Components.Catalog;
using GameStudio.Components.Model;

namespace GameStudio.Components.Manifest;

/// <summary>
/// When a requirement applies. A conditional requirement is skipped
/// entirely - not resolved, not downloaded - when its condition does not
/// hold, so a build that does not need a component never asks for it.
/// </summary>
public enum ComponentCondition
{
    /// <summary>The component is required in every configuration.</summary>
    Always,

    /// <summary>The component is required only when the managed local database is selected.</summary>
    ManagedDatabase,
}

/// <summary>
/// One requirement from the application's embedded manifest: the
/// component the build depends on, the versions it accepts, when the
/// requirement applies, and how an existing installation on the machine is
/// detected and health-checked. The detect rules and health check live in
/// the manifest - shipped with the app - so reuse and discovery work
/// offline, before any catalog is downloaded; the catalog only adds
/// downloadable artefacts.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Kind">The component kind.</param>
/// <param name="Range">The accepted version range.</param>
/// <param name="Required">True when the application cannot run without the component when the condition holds.</param>
/// <param name="Description">A human-readable summary shown in the first-run wizard and dialogs.</param>
/// <param name="Condition">When the requirement applies; defaults to <see cref="ComponentCondition.Always"/>.</param>
/// <param name="Detect">Per-operating-system detection rules keyed <c>windows</c>, <c>linux</c> or <c>osx</c>; optional when the component is never discovered on the machine.</param>
/// <param name="HealthCheck">The command that must succeed for the component to count as healthy.</param>
public sealed record ComponentRequirement(
    ComponentId Id,
    ComponentKind Kind,
    VersionRange Range,
    bool Required,
    string Description,
    ComponentCondition Condition = ComponentCondition.Always,
    IReadOnlyDictionary<string, DetectRule>? Detect = null,
    HealthCheck? HealthCheck = null)
{
    /// <summary>
    /// Converts the requirement to its JSON-friendly shape.
    /// </summary>
    /// <returns>The DTO.</returns>
    internal RequirementDto ToDto()
    {
        return new RequirementDto
        {
            Id = Id.Value,
            Kind = Kind.ToString().ToLowerInvariant(),
            Range = Range.ToString(),
            Required = Required,
            Condition = ConditionToString(Condition),
            Description = Description,
            Detect = Detect?.ToDictionary(
                pair => pair.Key,
                pair => (DetectRuleDto?)new DetectRuleDto
                {
                    ExecutableName = pair.Value.ExecutableName,
                    PathCandidates = pair.Value.PathCandidates.ToList(),
                    VersionArguments = pair.Value.VersionArguments.ToList(),
                    VersionPattern = pair.Value.VersionPattern,
                    EnvironmentVariables = pair.Value.EnvironmentVariables?.ToList(),
                }),
            HealthCheck = HealthCheck is null ? null : new HealthCheckDto
            {
                Path = HealthCheck.Path,
                Arguments = HealthCheck.Arguments.ToList(),
            },
        };
    }

    /// <summary>
    /// Gets a value indicating whether this requirement applies to the
    /// selected database configuration.
    /// </summary>
    /// <param name="managedDatabaseSelected">True when the user or policy selected the managed local database.</param>
    /// <returns>True when the requirement must be satisfied for this run.</returns>
    public bool AppliesTo(bool managedDatabaseSelected)
    {
        return Condition switch
        {
            ComponentCondition.Always => true,
            ComponentCondition.ManagedDatabase => managedDatabaseSelected,
            _ => false,
        };
    }

    internal static string? ConditionToString(ComponentCondition condition)
    {
        return condition switch
        {
            ComponentCondition.Always => "always",
            ComponentCondition.ManagedDatabase => "managed-database",
            _ => condition.ToString().ToLowerInvariant(),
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
    public const int CurrentSchemaVersion = 2;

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
        foreach (var requirement in requirements)
        {
            ValidateStatefulRange(requirement);
        }

        return new RequirementsManifest(CurrentSchemaVersion, requirements);
    }

    /// <summary>
    /// The requirements that apply to the selected database
    /// configuration: a requirement conditioned on the managed database is
    /// skipped when the application connects to an external server
    /// instead.
    /// </summary>
    /// <param name="managedDatabaseSelected">True when the managed local database is selected.</param>
    /// <returns>The applicable requirements, in declaration order.</returns>
    public IReadOnlyList<ComponentRequirement> Applicable(bool managedDatabaseSelected)
    {
        return Requirements.Where(requirement => requirement.AppliesTo(managedDatabaseSelected)).ToList();
    }

    /// <summary>
    /// Finds a requirement by component identifier.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <returns>The requirement, or null when this build does not declare the component.</returns>
    public ComponentRequirement? Find(ComponentId id)
    {
        return Requirements.FirstOrDefault(requirement => requirement.Id == id);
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

            var condition = ParseCondition(id, requirement.Condition);
            var detect = ParseDetect(id, requirement.Detect);
            var healthCheck = ParseHealthCheck(id, requirement.HealthCheck);
            var parsed = new ComponentRequirement(
                id,
                kind,
                range,
                requirement.Required,
                requirement.Description ?? string.Empty,
                condition,
                detect,
                healthCheck);

            ValidateStatefulRange(parsed);
            requirements.Add(parsed);
        }

        return new RequirementsManifest(dto.SchemaVersion, requirements);
    }

    /// <summary>
    /// A stateful component (kind <c>service</c>, for example a database
    /// engine) keeps data on disk that only opens with the major version
    /// that created it. An open-ended range would let a newer major
    /// silently take over an existing data directory, so such a
    /// requirement must pin its major with an upper bound
    /// (<c>&gt;=17.0 &lt;18</c>). This is a manifest error at build
    /// time, not a surprise at first launch on a user machine.
    /// </summary>
    /// <param name="requirement">The requirement to check.</param>
    /// <exception cref="InvalidManifestException">The requirement is stateful and its range has no upper bound.</exception>
    private static void ValidateStatefulRange(ComponentRequirement requirement)
    {
        if (requirement.Kind == ComponentKind.Service
            && requirement.Range.Exact is null
            && requirement.Range.Maximum is null)
        {
            throw new InvalidManifestException(
                $"Requirement '{requirement.Id}' is a service component, whose data only opens with the major " +
                $"version that created it, but its range '{requirement.Range}' has no upper bound. Pin the major, " +
                "for example '>=17.0 <18', so a newer major can never take over an existing data directory.");
        }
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

    private static ComponentCondition ParseCondition(ComponentId id, string? condition)
    {
        if (string.IsNullOrWhiteSpace(condition) || condition.Equals("always", StringComparison.OrdinalIgnoreCase))
        {
            return ComponentCondition.Always;
        }

        if (condition.Equals("managed-database", StringComparison.OrdinalIgnoreCase))
        {
            return ComponentCondition.ManagedDatabase;
        }

        throw new InvalidManifestException(
            $"Requirement '{id}' has unknown condition '{condition}'. Expected 'always' or 'managed-database'.");
    }

    private static IReadOnlyDictionary<string, DetectRule>? ParseDetect(ComponentId id, Dictionary<string, DetectRuleDto?>? detect)
    {
        if (detect is null || detect.Count == 0)
        {
            return null;
        }

        var rules = new Dictionary<string, DetectRule>(StringComparer.Ordinal);
        foreach (var (operatingSystem, rule) in detect)
        {
            if (operatingSystem is not ("windows" or "linux" or "osx"))
            {
                throw new InvalidManifestException(
                    $"Requirement '{id}' has a detect rule for unknown OS '{operatingSystem}'.");
            }

            if (string.IsNullOrWhiteSpace(rule?.ExecutableName)
                || string.IsNullOrWhiteSpace(rule.VersionPattern)
                || rule.VersionArguments is null)
            {
                throw new InvalidManifestException(
                    $"Requirement '{id}' has a malformed {operatingSystem} detect rule.");
            }

            var parsed = new DetectRule(
                rule.ExecutableName!,
                rule.PathCandidates ?? [],
                rule.VersionArguments,
                rule.VersionPattern,
                rule.EnvironmentVariables);
            if (parsed.CompileVersionRegex() is null)
            {
                throw new InvalidManifestException(
                    $"Requirement '{id}' has an invalid version pattern in its {operatingSystem} detect rule.");
            }

            rules[operatingSystem] = parsed;
        }

        return rules;
    }

    private static HealthCheck? ParseHealthCheck(ComponentId id, HealthCheckDto? healthCheck)
    {
        if (healthCheck is null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(healthCheck.Path) || healthCheck.Arguments is null)
        {
            throw new InvalidManifestException($"Requirement '{id}' has a malformed health check.");
        }

        return new HealthCheck(healthCheck.Path, healthCheck.Arguments);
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
