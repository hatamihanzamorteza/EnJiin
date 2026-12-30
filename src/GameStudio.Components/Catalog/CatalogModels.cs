using System.Text.RegularExpressions;
using GameStudio.Components.Model;

namespace GameStudio.Components.Catalog;

/// <summary>
/// The archive format of a downloaded artefact.
/// </summary>
public enum ArchiveType
{
    /// <summary>A zip archive extracted into the component directory.</summary>
    Zip,

    /// <summary>A gzip-compressed tar archive extracted into the component directory.</summary>
    TarGz,

    /// <summary>A single file stored verbatim, named by the entry point.</summary>
    Raw,
}

/// <summary>
/// One downloadable artefact of a component version, for one runtime
/// identifier (for example <c>linux-x64</c> or <c>win-x64</c>).
/// </summary>
/// <param name="RuntimeId">The .NET runtime identifier this artefact runs on.</param>
/// <param name="Url">The primary download URL.</param>
/// <param name="Mirrors">Additional URLs tried in order when the primary fails.</param>
/// <param name="Sha256">The expected SHA-256 hash of the downloaded bytes, hex-encoded.</param>
/// <param name="Size">The exact size of the download in bytes, for disk-space preflight and resume validation.</param>
/// <param name="ArchiveType">How the downloaded bytes are stored.</param>
/// <param name="EntryPoint">The main executable or entry file inside the component directory, using forward slashes.</param>
public sealed record CatalogArtefact(
    string RuntimeId,
    string Url,
    IReadOnlyList<string> Mirrors,
    string Sha256,
    long Size,
    ArchiveType ArchiveType,
    string EntryPoint)
{
    /// <summary>
    /// All URLs of this artefact, primary first.
    /// </summary>
    /// <returns>The URL list to try in order.</returns>
    public IEnumerable<string> AllUrls()
    {
        yield return Url;
        foreach (var mirror in Mirrors)
        {
            yield return mirror;
        }
    }
}

/// <summary>
/// How a component version is detected when it is already installed on
/// the machine (system discovery). The probe runs an executable, and the
/// first capture group of <paramref name="VersionPattern"/> must extract
/// the semantic version.
/// </summary>
/// <param name="ExecutableName">The executable to probe, resolved from the path candidates or the system PATH.</param>
/// <param name="PathCandidates">Absolute paths or well-known sub-paths to look in, tried before the PATH.</param>
/// <param name="VersionArguments">Arguments that make the executable print its version.</param>
/// <param name="VersionPattern">A regular expression whose first capture group is the semantic version.</param>
/// <param name="EnvironmentVariables">Environment variables whose value is a component location (for example <c>PGBIN</c>, <c>PGHOME</c>, <c>PGROOT</c>); set or unset, each is probed and reported.</param>
public sealed record DetectRule(
    string ExecutableName,
    IReadOnlyList<string> PathCandidates,
    IReadOnlyList<string> VersionArguments,
    string VersionPattern,
    IReadOnlyList<string>? EnvironmentVariables = null)
{
    internal Regex? CompileVersionRegex()
    {
        try
        {
            return new Regex(VersionPattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>
/// A command that must exit successfully for the component to count as
/// healthy after a managed install or an external discovery.
/// </summary>
/// <param name="Path">The executable inside the component directory, using forward slashes; for external components, the probed executable.</param>
/// <param name="Arguments">The arguments to pass.</param>
public sealed record HealthCheck(string Path, IReadOnlyList<string> Arguments);

/// <summary>
/// One published version of a component with all platform artefacts and
/// detection rules.
/// </summary>
/// <param name="Version">The semantic version.</param>
/// <param name="Licence">The licence name shown to the user before acquisition.</param>
/// <param name="Artefacts">The per-platform artefacts.</param>
/// <param name="Detect">The per-operating-system detection rules, keyed by <c>windows</c>, <c>linux</c> or <c>osx</c>.</param>
/// <param name="HealthCheck">The optional health check command.</param>
public sealed record CatalogVersion(
    ComponentVersion Version,
    string Licence,
    IReadOnlyList<CatalogArtefact> Artefacts,
    IReadOnlyDictionary<string, DetectRule> Detect,
    HealthCheck? HealthCheck);

/// <summary>
/// One component in the catalog: every published version.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Kind">The component kind.</param>
/// <param name="Description">A human-readable summary.</param>
/// <param name="Versions">The published versions, highest first.</param>
public sealed record CatalogEntry(
    ComponentId Id,
    ComponentKind Kind,
    string Description,
    IReadOnlyList<CatalogVersion> Versions);
