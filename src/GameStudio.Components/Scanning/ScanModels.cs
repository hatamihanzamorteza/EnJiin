namespace GameStudio.Components.Scanning;

/// <summary>
/// One location the scan looked at, with what it found there. Every
/// probe is reported - including the ones that found nothing - so the
/// wizard and the <c>components scan</c> command can show exactly
/// where the machine was searched ("Where I looked").
/// </summary>
/// <param name="Kind">Where the location came from: <c>registry</c>, <c>environment</c>, <c>folder</c>, <c>path</c>, <c>remembered</c> or <c>user-chosen</c>.</param>
/// <param name="Location">The concrete location, ready to show to a user.</param>
/// <param name="Result">What the probe found: <c>not found</c>, <c>not set</c>, <c>no match</c>, <c>found</c>, <c>no installation recorded</c>, <c>did not run</c>, <c>version ...</c>.</param>
/// <param name="Detail">Optional extra context, for example the version found or why a binary did not run.</param>
public sealed record ScanProbe(string Kind, string Location, string Result, string? Detail = null)
{
    /// <summary>Formats the probe as one line for reports and logs.</summary>
    /// <returns>The line, without a trailing separator.</returns>
    public string ToLine() => Detail is null ? $"{Location} - {Result}" : $"{Location} - {Result} ({Detail})";
}

/// <summary>
/// How one installation that was found relates to what the build needs.
/// The order matters: a different major than the data directory is
/// reported before range fit, because the data-safety rule is absolute
/// (ADR 0014).
/// </summary>
public enum InstallationFit
{
    /// <summary>The version is inside the required range (and matches the data's major when one is bound).</summary>
    Usable,

    /// <summary>Below the required range.</summary>
    TooOld,

    /// <summary>Above the required range.</summary>
    TooNew,

    /// <summary>A different major than the local data directory belongs to.</summary>
    DifferentMajorThanData,

    /// <summary>The executable exists but did not run or printed no version: wrong architecture, missing runtime libraries or a damaged installation.</summary>
    NotRunnable,
}

/// <summary>
/// One installation the scan found, with how it fits what this build
/// requires. Found-but-unusable installations are reported, never
/// hidden: "too old" tells the user a download is the way forward,
/// "did not run" tells them the architecture story.
/// </summary>
/// <param name="ExecutablePath">The absolute executable that was found.</param>
/// <param name="SemanticVersion">The parsed version it printed, when it ran.</param>
/// <param name="Fit">How it relates to the requirement.</param>
/// <param name="Detail">The plain-language reason for <paramref name="Fit"/>, shown to the user.</param>
/// <param name="ArchitectureNote">Set when the binary's architecture differs from the running process (emulation or Rosetta), for example "x64 binary running under emulation on this ARM64 system".</param>
/// <param name="SourceKind">The probe kind that found it.</param>
public sealed record ScannedInstallation(
    string ExecutablePath,
    GameStudio.Components.Model.ComponentVersion? SemanticVersion,
    InstallationFit Fit,
    string Detail,
    string? ArchitectureNote = null,
    string SourceKind = "folder")
{
    /// <summary>Gets the version as text, or "unknown" when the binary did not run.</summary>
    public string Version => SemanticVersion?.ToString() ?? "unknown";
}

/// <summary>
/// The complete result of scanning this machine for one requirement:
/// every location probed and every installation found. The same report
/// drives the wizard's "Where I looked" list, the resolver's
/// not-found messages and the <c>components scan</c> command, so the
/// three can never disagree.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Probes">Every probe, in search order.</param>
/// <param name="Installations">Every installation found, in search order, usable or not.</param>
public sealed record ScanReport(
    string Id,
    IReadOnlyList<ScanProbe> Probes,
    IReadOnlyList<ScannedInstallation> Installations)
{
    /// <summary>
    /// One plain-language sentence about what the search found: the
    /// count of usable installations with their versions, or the
    /// count of places searched when nothing usable exists.
    /// </summary>
    public string Summary
    {
        get
        {
            var usable = Installations.Where(i => i.Fit == InstallationFit.Usable).ToList();
            if (usable.Count > 0)
            {
                return $"{usable.Count} usable installation(s): " +
                    string.Join(", ", usable.Select(i => $"{i.Version} at {i.ExecutablePath}"));
            }

            var rejected = Installations.ToList();
            if (rejected.Count > 0)
            {
                return $"{rejected.Count} installation(s) found, none usable: " +
                    string.Join("; ", rejected.Select(i => $"{i.Version} at {i.ExecutablePath} ({i.Detail})"));
            }

            return $"nothing found in {Probes.Count} location(s)";
        }
    }

    /// <summary>
    /// The best installation to use: the highest usable version, or
    /// null when none is usable. This is the one resolution picks.
    /// </summary>
    public ScannedInstallation? BestUsable =>
        Installations.Where(i => i.Fit == InstallationFit.Usable)
            .OrderByDescending(i => i.SemanticVersion)
            .FirstOrDefault();

    /// <summary>
    /// Kinds of locations that were searched, as one readable list,
    /// for example "registry, environment, folder, path".
    /// </summary>
    public string SearchedKinds => Probes.Count == 0
        ? string.Empty
        : string.Join(", ", Probes.Select(p => p.Kind).Distinct(StringComparer.Ordinal));
}
