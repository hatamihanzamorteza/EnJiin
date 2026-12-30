using GameStudio.Application;
using GameStudio.Platform.Storage;

namespace GameStudio.UI.Services;

/// <summary>
/// The user's collected first-run choices, ready to persist and to
/// provision.
/// </summary>
/// <param name="Storage">The resolved storage roots the user confirmed.</param>
/// <param name="Settings">The settings as they should be persisted, including the database mode and component paths.</param>
/// <param name="ExternalConnectionString">The external connection string to store, when external mode was selected; null keeps any stored secret.</param>
/// <param name="DownloadFolders">The folders consented downloads unpack into, by component id, when the user chose a folder other than the components root. Downloads whose folder stayed the default install into the managed store and are not listed.</param>
public sealed record FirstRunChoices(
    ResolvedStorage Storage,
    AppSettings Settings,
    string? ExternalConnectionString,
    IReadOnlyDictionary<string, string>? DownloadFolders = null)
{
    /// <summary>Gets the download folders as a never-null map.</summary>
    public IReadOnlyDictionary<string, string> Downloads => DownloadFolders ?? EmptyFolders;

    private static readonly IReadOnlyDictionary<string, string> EmptyFolders =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>
/// The outcome of provisioning after the user confirmed the choices:
/// either every step succeeded, or the failing step is named with its
/// message and the diagnostics.
/// </summary>
/// <param name="Succeeded">Whether provisioning completed.</param>
/// <param name="FailedStep">The display name of the failing step, when one failed.</param>
/// <param name="FailureMessage">The plain-language failure message, when one failed.</param>
/// <param name="Diagnostics">The redacted diagnostics for the detail view.</param>
/// <param name="DatabaseConnectionString">The validated connection string, on success.</param>
/// <param name="ComponentStatuses">The component statuses reconciliation produced, on success.</param>
public sealed record FirstRunOutcome(
    bool Succeeded,
    string? FailedStep,
    string? FailureMessage,
    string Diagnostics,
    string? DatabaseConnectionString,
    IReadOnlyList<ComponentStatus>? ComponentStatuses)
{
    /// <summary>A successful outcome with everything the host needs.</summary>
    public static FirstRunOutcome Success(
        string databaseConnectionString,
        IReadOnlyList<ComponentStatus> componentStatuses) =>
        new(true, null, null, string.Empty, databaseConnectionString, componentStatuses);

    /// <summary>A failed outcome naming the step.</summary>
    public static FirstRunOutcome Failure(string failedStep, string message, string diagnostics) =>
        new(false, failedStep, message, diagnostics, null, null);
}

/// <summary>
/// Runs everything the application needs after the user confirmed the
/// first-run choices: component reconciliation, the database and the
/// migrations. A port so the wizard's provisioning step stays
/// testable; the desktop host implements it with the startup pipeline's
/// own steps.
/// </summary>
public interface IFirstRunProvisioner
{
    /// <summary>
    /// Provisions with the confirmed choices, reporting progress as one
    /// line per step.
    /// </summary>
    /// <param name="choices">The confirmed choices.</param>
    /// <param name="progress">Receives human-readable progress lines.</param>
    /// <param name="cancellationToken">Cancels provisioning.</param>
    /// <returns>The outcome.</returns>
    Task<FirstRunOutcome> ProvisionAsync(
        FirstRunChoices choices,
        IProgress<string> progress,
        CancellationToken cancellationToken);
}

/// <summary>
/// Tests an external database connection string before it is saved. A
/// port so the wizard's database step stays testable; the desktop host
/// implements it with the real PostgreSQL client.
/// </summary>
public interface IExternalDatabaseTester
{
    /// <summary>
    /// Tries to connect with the candidate connection string.
    /// </summary>
    /// <param name="connectionString">The candidate string.</param>
    /// <param name="cancellationToken">Cancels the attempt.</param>
    /// <returns>Null when the connection works, otherwise a plain-language reason.</returns>
    Task<string?> TestAsync(string connectionString, CancellationToken cancellationToken);
}

/// <summary>
/// Checks whether the operating system can run the components a
/// download would install. A port so the wizard's components step stays
/// testable; the desktop host implements it with the Windows Visual C++
/// Redistributable check, which the PostgreSQL binaries need.
/// </summary>
public interface IComponentPrerequisiteChecker
{
    /// <summary>
    /// Checks the prerequisite, best effort.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>True when downloaded components can run on this machine.</returns>
    bool IsSatisfied(CancellationToken cancellationToken);

    /// <summary>
    /// Gets the actionable message shown when the prerequisite is
    /// missing, including the official download link.
    /// </summary>
    string MissingMessage { get; }
}
