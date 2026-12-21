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

    public string? Description { get; set; }
}
