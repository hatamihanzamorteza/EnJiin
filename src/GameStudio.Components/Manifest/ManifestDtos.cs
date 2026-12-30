namespace GameStudio.Components.Manifest;

// JSON shapes of the requirements manifest. Internal to the component
// library; the public surface speaks in validated records.

internal sealed class ManifestDto
{
    public int SchemaVersion { get; set; }

    public List<RequirementDto>? Requirements { get; set; }
}

internal sealed class RequirementDto
{
    public string Id { get; set; } = string.Empty;

    public string Kind { get; set; } = string.Empty;

    public string Range { get; set; } = string.Empty;

    public bool Required { get; set; }

    public string? Condition { get; set; }

    public string? Description { get; set; }

    public Dictionary<string, DetectRuleDto?>? Detect { get; set; }

    public HealthCheckDto? HealthCheck { get; set; }
}

internal sealed class DetectRuleDto
{
    public string? ExecutableName { get; set; }

    public List<string>? PathCandidates { get; set; }

    public List<string>? VersionArguments { get; set; }

    public string? VersionPattern { get; set; }

    public List<string>? EnvironmentVariables { get; set; }
}

internal sealed class HealthCheckDto
{
    public string? Path { get; set; }

    public List<string>? Arguments { get; set; }
}
