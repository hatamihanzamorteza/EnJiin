namespace GameStudio.SharedKernel;

/// <summary>
/// A discrete failure with a stable, machine-readable code and a
/// human-readable description.
/// </summary>
/// <param name="Code">The stable error code, for example "Project.NameRequired".</param>
/// <param name="Description">The human-readable explanation of the failure.</param>
public sealed record Error(string Code, string Description);
