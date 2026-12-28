using GameStudio.Application;

namespace GameStudio.UI.Services;

/// <summary>
/// The file operations of the component storage page, as one port so
/// the page stays free of direct I/O and the tests can fake it.
/// </summary>
public interface IComponentFileOperations
{
    /// <summary>Checks whether a directory exists.</summary>
    /// <param name="path">The directory.</param>
    /// <returns>True when it exists.</returns>
    bool DirectoryExists(string path);

    /// <summary>Measures a directory tree, best effort.</summary>
    /// <param name="path">The directory.</param>
    /// <returns>The total bytes, or null when it cannot be read.</returns>
    long? DirectorySize(string path);

    /// <summary>Copies a directory tree into a destination that must not exist.</summary>
    /// <param name="source">The tree to copy.</param>
    /// <param name="destination">The copy destination.</param>
    void CopyTree(string source, string destination);

    /// <summary>Counts the files and bytes of a directory tree.</summary>
    /// <param name="path">The directory.</param>
    /// <returns>The file count and the total bytes.</returns>
    (int Files, long Bytes) CountTree(string path);

    /// <summary>Deletes a directory tree, best effort.</summary>
    /// <param name="path">The directory.</param>
    void DeleteDirectory(string path);
}

/// <summary>
/// The host's window into the operating system: opening folders and
/// links, and the clipboard. A port so the settings view models stay
/// testable; the desktop host implements it with the platform APIs.
/// </summary>
public interface IHostIntegration
{
    /// <summary>Opens a directory in the system file browser.</summary>
    /// <param name="path">The directory to open.</param>
    void OpenDirectory(string path);

    /// <summary>Opens a link in the system browser.</summary>
    /// <param name="url">The link to open.</param>
    void OpenLink(string url);

    /// <summary>Copies text to the clipboard.</summary>
    /// <param name="text">The text to copy.</param>
    void CopyToClipboard(string text);
}

/// <summary>
/// One snapshot of the database configuration for the settings page:
/// the selected mode, the managed cluster's facts and where its backups
/// are, so the page can show them without any I/O of its own.
/// </summary>
/// <param name="Mode">The selected database mode.</param>
/// <param name="ClusterMajor">The major version the managed cluster was created with, when a cluster exists.</param>
/// <param name="DataDirectory">The managed cluster's data directory, when a cluster exists.</param>
/// <param name="BackupDirectory">The directory receiving pre-migration and upgrade backups.</param>
public sealed record DatabaseStatusSnapshot(
    DatabaseMode Mode,
    int? ClusterMajor,
    string? DataDirectory,
    string BackupDirectory);

/// <summary>
/// Reads the database configuration snapshot. Implemented by the
/// desktop host, which owns the resolved roots and the PG_VERSION
/// reader.
/// </summary>
public interface IDatabaseStatusProvider
{
    /// <summary>
    /// Takes the snapshot.
    /// </summary>
    /// <returns>The database status.</returns>
    DatabaseStatusSnapshot GetStatus();
}

/// <summary>
/// Builds the redacted diagnostics text and names the log directory, so
/// the settings page can offer exactly what the failure window offers.
/// </summary>
public interface IDiagnosticsProvider
{
    /// <summary>Gets the directory holding the application's log files.</summary>
    string? LogDirectory { get; }

    /// <summary>
    /// Builds the diagnostics text with secrets and personal paths
    /// redacted.
    /// </summary>
    /// <returns>Multi-line diagnostics text safe to copy anywhere.</returns>
    string BuildRedactedDiagnostics();
}

/// <summary>
/// The about page's facts: version, commit, licences and the shipped
/// compliance documents.
/// </summary>
/// <param name="Version">The product version.</param>
/// <param name="Commit">The source revision this build was made from, when known.</param>
/// <param name="Licence">The licence of the product itself.</param>
/// <param name="LicencePath">The shipped licence document, when present.</param>
/// <param name="NoticesPath">The shipped THIRD-PARTY-NOTICES file, when present.</param>
/// <param name="SbomPath">The shipped CycloneDX SBOM file, when present.</param>
public sealed record AboutInfo(
    string Version,
    string? Commit,
    string Licence,
    string? LicencePath,
    string? NoticesPath,
    string? SbomPath);

/// <summary>
/// Reads the about facts from the build and the installation.
/// </summary>
public interface IAboutInfoProvider
{
    /// <summary>
    /// Reads the about facts.
    /// </summary>
    /// <returns>The about information.</returns>
    AboutInfo Load();
}

/// <summary>
/// The update facts of the settings page: the recorded state of the
/// last check, and a check on demand.
/// </summary>
public interface IUpdateSettingsService
{
    /// <summary>Gets when the last check happened, when one ever did.</summary>
    DateTimeOffset? LastCheckUtc { get; }

    /// <summary>
    /// Checks the update feed now.
    /// </summary>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The availability the check found, or the quiet failure reason.</returns>
    Task<UpdateAvailability> CheckNowAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The production file operations of the component storage page: plain
/// directory I/O behind the port, so the page itself holds no I/O.
/// </summary>
public sealed class ComponentFileOperations : IComponentFileOperations
{
    /// <inheritdoc />
    public bool DirectoryExists(string path)
    {
        return Directory.Exists(path);
    }

    /// <inheritdoc />
    public long? DirectorySize(string path)
    {
        if (!Directory.Exists(path))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)
                .Sum(file => new FileInfo(file).Length);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: false);
        }
    }

    /// <inheritdoc />
    public (int Files, long Bytes) CountTree(string path)
    {
        var files = 0;
        long bytes = 0;
        foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
        {
            files++;
            bytes += new FileInfo(file).Length;
        }

        return (files, bytes);
    }

    /// <inheritdoc />
    public void DeleteDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }
}
