using System.Runtime.InteropServices;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Store;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;

namespace GameStudio.Components.Resolution;

/// <summary>
/// How a resolved component is provided to the application.
/// </summary>
public enum ComponentOrigin
{
    /// <summary>Installed in the managed component store.</summary>
    Managed,

    /// <summary>Found on the user's machine (user-chosen path or system discovery).</summary>
    External,

    /// <summary>Shipped inside the application install.</summary>
    Bundled,
}

/// <summary>
/// A component that is present and usable on this machine right now.
///
/// The location contract (ADR 0006) is unambiguous: <paramref name="Root"/>
/// is the install root - the directory you would version or remove as a
/// unit - and <paramref name="BinDirectory"/> is the directory that
/// contains the component's executables. The entry point always lives
/// directly inside <paramref name="BinDirectory"/>. Consumers must never
/// append <c>bin</c> to <paramref name="Root"/> again: for a PostgreSQL
/// install root <c>C:\Program Files\PostgreSQL\17</c> the bin directory is
/// <c>...\17\bin</c>, for a discovered PATH directory the two are the
/// same, and for a managed store install with entry point
/// <c>bin/postgres</c> the bin directory is
/// <c>&lt;store&gt;/postgresql/17.5.0/bin</c>. One contract, every origin.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Version">The validated version.</param>
/// <param name="Origin">Where the component comes from.</param>
/// <param name="Root">The install root directory.</param>
/// <param name="BinDirectory">The directory containing the executables.</param>
/// <param name="EntryPoint">The main executable, a file name inside <paramref name="BinDirectory"/>, forward slashes.</param>
/// <param name="Note">A human-readable provenance note, for example which precedence rule matched and why a candidate was chosen.</param>
public sealed record ResolvedComponent(
    ComponentId Id,
    ComponentVersion Version,
    ComponentOrigin Origin,
    string Root,
    string BinDirectory,
    string EntryPoint,
    string Note);

/// <summary>
/// The outcome of resolving one requirement: the component when it
/// resolved, and the search report when it did not. The report names
/// every directory that was probed and why each was rejected, so failure
/// messages can tell the user exactly what was looked for and where.
/// </summary>
/// <param name="Component">The resolved component, or null.</param>
/// <param name="Report">The search report when nothing resolved, or null.</param>
public sealed record ComponentResolution(ResolvedComponent? Component, string? Report);

/// <summary>
/// Probes the machine for components that are already installed. The
/// probe doubles as the architecture check: a binary that does not match
/// the machine's architecture does not execute, so its version probe
/// fails, and the detection fails with it.
/// </summary>
public interface ISystemComponentDetector
{
    /// <summary>
    /// Detects an installed component.
    /// </summary>
    /// <param name="id">The component identifier, for error messages.</param>
    /// <param name="rule">The detection rule from the requirements manifest.</param>
    /// <param name="range">The versions the application accepts.</param>
    /// <param name="customDirectory">A user-chosen directory probed before the system locations.</param>
    /// <param name="probeLog">When not null, every probed path and its outcome is appended, for not-found messages.</param>
    /// <returns>The best detected installation and its version, or null.</returns>
    DetectedComponent? Detect(
        ComponentId id,
        DetectRule rule,
        VersionRange range,
        string? customDirectory,
        List<string>? probeLog = null);
}

/// <summary>
/// A component found on the machine.
/// </summary>
/// <param name="Version">The probed version.</param>
/// <param name="BinDirectory">The directory containing the executable.</param>
/// <param name="ExecutablePath">The absolute probed executable.</param>
/// <param name="Note">Why this candidate was chosen, for the provenance note.</param>
public sealed record DetectedComponent(
    ComponentVersion Version,
    string BinDirectory,
    string ExecutablePath,
    string Note);

/// <summary>
/// The production detector. Candidate directories come from the
/// user-chosen directory, the rule's path candidates (environment
/// variables, version-folder wildcards and <c>registry:</c> lookups
/// through the expander) and the system PATH, in that order. Every
/// candidate is probed, and the highest version inside the required range
/// wins, so a machine with PostgreSQL 16 and 17 installed reuses 17. The
/// user-chosen directory accepts both an install root (the executable in
/// its <c>bin</c> subdirectory) and the bin directory itself, matching
/// what the recovery window tells users to enter.
/// </summary>
public sealed class SystemComponentDetector : ISystemComponentDetector
{
    private readonly IProcessRunner _processRunner;
    private readonly IPathCandidateExpander _expander;

    /// <summary>
    /// Initializes the detector.
    /// </summary>
    /// <param name="processRunner">Runs version probes.</param>
    /// <param name="expander">Expands path candidates; null uses environment variables and wildcards without registry lookups.</param>
    public SystemComponentDetector(IProcessRunner processRunner, IPathCandidateExpander? expander = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _expander = expander ?? new PathCandidateExpander();
    }

    /// <inheritdoc />
    public DetectedComponent? Detect(
        ComponentId id,
        DetectRule rule,
        VersionRange range,
        string? customDirectory,
        List<string>? probeLog = null)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var executableName = GetExecutableName(rule.ExecutableName);

        // Phase 1: the user-chosen directory is an explicit instruction -
        // the first in-range installation it contains wins, even when a
        // newer one exists elsewhere on the machine.
        if (!string.IsNullOrWhiteSpace(customDirectory))
        {
            foreach (var variant in VariantPaths(customDirectory, executableName))
            {
                if (!File.Exists(variant))
                {
                    probeLog?.Add($"{variant} - not found");
                    continue;
                }

                var detected = ProbeOne(variant, rule, range, probeLog, "configured directory");
                if (detected is not null)
                {
                    return detected;
                }
            }
        }

        // Phase 2: system discovery. Every candidate is probed and the
        // highest version in range wins, not the first that happens to
        // respond.
        var hits = new List<DetectedComponent>();
        foreach (var candidate in SystemProbeCandidates(executableName, rule.PathCandidates, probeLog))
        {
            var detected = ProbeOne(candidate, rule, range, probeLog, "discovery");
            if (detected is not null)
            {
                hits.Add(detected);
            }
        }

        if (hits.Count == 0)
        {
            return null;
        }

        var best = hits.OrderByDescending(hit => hit.Version).First();
        var others = hits.Where(hit => !ReferenceEquals(hit, best)).Select(hit => hit.Version.ToString()).ToList();
        var choice = hits.Count == 1
            ? best.Note
            : $"{best.Note}; the highest of the {hits.Count} matching installations (also found: {string.Join(", ", others)})";

        return best with { Note = choice };
    }

    private DetectedComponent? ProbeOne(
        string candidate,
        DetectRule rule,
        VersionRange range,
        List<string>? probeLog,
        string provenance)
    {
        var version = RunProbe(candidate, rule);
        if (version is null)
        {
            probeLog?.Add($"{candidate} - did not run or no version printed");
            return null;
        }

        if (!range.IsSatisfiedBy(version))
        {
            probeLog?.Add($"{candidate} - version {version} outside the required range {range}");
            return null;
        }

        probeLog?.Add($"{candidate} - version {version}");
        return new DetectedComponent(
            version,
            Path.GetDirectoryName(candidate)!,
            candidate,
            $"version {version} at {candidate} (via {provenance})");
    }

    private ComponentVersion? RunProbe(string candidate, DetectRule rule)
    {
        ProcessResult result;
        try
        {
            result = _processRunner.RunAsync(candidate, rule.VersionArguments, TimeSpan.FromSeconds(15))
                .GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            // The probe could not even be launched.
            return null;
        }

        if (!result.Succeeded)
        {
            // A probe that fails to run (wrong architecture, missing
            // runtime dependency) disqualifies this candidate.
            return null;
        }

        return ExtractVersion(result.StandardOutput + Environment.NewLine + result.StandardError, rule);
    }

    private static ComponentVersion? ExtractVersion(string probeOutput, DetectRule rule)
    {
        var regex = rule.CompileVersionRegex();
        if (regex is null)
        {
            return null;
        }

        var match = regex.Match(probeOutput);
        if (!match.Success || match.Groups.Count < 2)
        {
            return null;
        }

        // Version probes print shortened versions ("17.5"), so parse
        // loosely and zero-pad.
        return ComponentVersion.TryParseLoose(match.Groups[1].Value, out var version) ? version : null;
    }

    /// <summary>
    /// Builds the system probe list from the rule's path candidates and
    /// the PATH. Each expanded candidate directory is accepted as install
    /// root (executable in <c>bin</c>) and as bin directory (executable
    /// directly inside), because packagers lay components out both ways;
    /// misses are recorded so the not-found message can name them.
    /// </summary>
    private IEnumerable<string> SystemProbeCandidates(
        string executableName,
        IReadOnlyList<string> pathCandidates,
        List<string>? probeLog)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var candidateTemplate in pathCandidates)
        {
            if (string.IsNullOrWhiteSpace(candidateTemplate))
            {
                continue;
            }

            foreach (var directory in _expander.Expand(candidateTemplate))
            {
                foreach (var variant in VariantPaths(directory, executableName))
                {
                    if (!File.Exists(variant))
                    {
                        probeLog?.Add($"{variant} - not found");
                        continue;
                    }

                    if (seen.Add(Path.GetFullPath(variant)))
                    {
                        yield return variant;
                    }
                }
            }
        }

        // Last resort: the system PATH, via the shell-independent lookup.
        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim(), executableName);
            if (File.Exists(candidate) && seen.Add(Path.GetFullPath(candidate)))
            {
                yield return candidate;
            }
        }
    }

    /// <summary>
    /// The executable directly inside the directory and inside its
    /// <c>bin</c> subdirectory, in that order.
    /// </summary>
    private static IEnumerable<string> VariantPaths(string directory, string executableName)
    {
        yield return Path.Combine(directory, executableName);
        yield return Path.Combine(directory, "bin", executableName);
    }

    private static string GetExecutableName(string executableName)
    {
        return OperatingSystem.IsWindows() ? executableName + ".exe" : executableName;
    }
}

/// <summary>
/// Decides where each required component comes from, in a fixed
/// precedence order: machine-policy pin, then the user-chosen path, then
/// the managed store, then system discovery. Only when all four miss
/// does the caller need to acquire. The resolver is pure logic over its
/// inputs; every precedence combination is unit-testable. Detection rules
/// come from the requirement itself (the embedded manifest), so
/// resolution works offline, before any catalog exists; the catalog is
/// consulted only when something must be downloaded.
/// </summary>
public sealed class ComponentResolver
{
    private readonly ManagedComponentStore _store;
    private readonly ISystemComponentDetector _detector;

    /// <summary>
    /// Initializes the resolver.
    /// </summary>
    /// <param name="store">The managed component store.</param>
    /// <param name="detector">The system component detector.</param>
    public ComponentResolver(ManagedComponentStore store, ISystemComponentDetector detector)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
    }

    /// <summary>
    /// Resolves one requirement without downloading anything.
    /// </summary>
    /// <param name="requirement">The requirement from the manifest, including its detection rules.</param>
    /// <param name="policy">The machine policy.</param>
    /// <param name="userPaths">User-chosen component directories by id.</param>
    /// <param name="requiredMajor">When set, only this major version is acceptable - used for stateful components whose data directory was created with that major. The resolver never switches a stateful component to another major.</param>
    /// <returns>The resolved component, or null when it must be acquired.</returns>
    public ResolvedComponent? Resolve(
        ComponentRequirement requirement,
        MachinePolicy policy,
        IReadOnlyDictionary<string, string>? userPaths,
        int? requiredMajor = null)
    {
        return ResolveDetailed(requirement, policy, userPaths, requiredMajor).Component;
    }

    /// <summary>
    /// Resolves one requirement and reports what was searched when
    /// nothing was found, so the failure message can be precise.
    /// </summary>
    /// <param name="requirement">The requirement from the manifest, including its detection rules.</param>
    /// <param name="policy">The machine policy.</param>
    /// <param name="userPaths">User-chosen component directories by id.</param>
    /// <param name="requiredMajor">When set, only this major version is acceptable - used for stateful components whose data directory was created with that major. The resolver never switches a stateful component to another major.</param>
    /// <returns>The resolution: the component, or the search report.</returns>
    public ComponentResolution ResolveDetailed(
        ComponentRequirement requirement,
        MachinePolicy policy,
        IReadOnlyDictionary<string, string>? userPaths,
        int? requiredMajor = null)
    {
        ArgumentNullException.ThrowIfNull(requirement);

        // A major pin narrows the accepted range to that major before any
        // origin is consulted, so the pin, the user path, the managed
        // store and discovery can never disagree about which major is
        // acceptable (ADR: major-version safety for stateful components).
        var effectiveRange = requirement.Range;
        if (requiredMajor is { } major)
        {
            effectiveRange = requirement.Range.IntersectWith(VersionRange.ForMajor(major));
            if (effectiveRange is null)
            {
                return new ComponentResolution(null, MajorOutsideRequirement(requirement, major));
            }
        }

        // 1. Machine policy pin: the exact version an administrator chose.
        if (policy.PinnedComponents is { } pins
            && pins.TryGetValue(requirement.Id.Value, out var pinnedText)
            && ComponentVersion.TryParse(pinnedText, out var pinnedVersion))
        {
            if (requiredMajor is { } pinnedMajor && pinnedVersion.Major != pinnedMajor)
            {
                // A pin onto another major would hand a stateful component
                // binaries that cannot open its data directory; the
                // administrator must fix the policy instead.
                return new ComponentResolution(
                    null,
                    $"machine policy pins {requirement.Id} to exactly {pinnedVersion}, but the local data " +
                    $"directory belongs to major {pinnedMajor}. EnJiin does not switch major versions " +
                    "automatically. Pin a " + pinnedMajor + ".x version instead, or run the database upgrade " +
                    "flow to move the data to " + pinnedVersion.Major + " first.");
            }

            var pinned = ResolveExact(requirement, pinnedVersion);
            if (pinned is not null)
            {
                return new ComponentResolution(
                    pinned with { Note = $"Pinned to {pinnedVersion} by machine policy. {pinned.Note}" },
                    null);
            }

            // A pinned version that is missing must be acquired, not
            // substituted with something else that happens to be present.
            return new ComponentResolution(
                null,
                $"machine policy pins {requirement.Id} to exactly {pinnedVersion} and that version was not found " +
                "on the machine or in the managed store; it must be acquired.");
        }

        // 2. User-chosen path.
        if (userPaths is not null
            && userPaths.TryGetValue(requirement.Id.Value, out var userPath)
            && !string.IsNullOrWhiteSpace(userPath))
        {
            var probeLog = new List<string>();
            var external = ResolveExternal(requirement, userPath, probeLog, effectiveRange);
            if (external is not null)
            {
                return new ComponentResolution(external, null);
            }

            var looked = string.Join("; ", probeLog);
            return new ComponentResolution(
                null,
                $"the configured directory '{userPath}' contains no usable {requirement.Id}: " +
                (looked.Length == 0
                    ? "the directory does not exist."
                    : $"probed {looked}.")
                + (requiredMajor is { } userMajor
                    ? $" Only major {userMajor} is acceptable, because the local data directory belongs to that major."
                    : string.Empty));
        }

        // 3. Managed store: the newest installed version in range.
        foreach (var stored in _store.FindAll(requirement.Id))
        {
            if (effectiveRange.IsSatisfiedBy(stored.Version)
                && Directory.Exists(_store.GetInstallDirectory(requirement.Id, stored.Version)))
            {
                return new ComponentResolution(FromStore(requirement.Id, stored, "Managed store, installed {0:yyyy-MM-dd}."), null);
            }
        }

        // 4. System discovery.
        var report = new List<string>();
        var discovered = ResolveExternal(requirement, null, report, effectiveRange);
        if (discovered is not null)
        {
            return new ComponentResolution(discovered, null);
        }

        var searched = string.Join("; ", report);
        var suffix = requiredMajor is { } discoveredMajor
            ? $" Only major {discoveredMajor} is acceptable, because the local data directory belongs to that major."
            : string.Empty;
        return new ComponentResolution(
            null,
            searched.Length == 0
                ? "no detection rule exists for this operating system, so the system was not searched." + suffix
                : $"the system search found nothing usable: {searched}." + suffix);
    }

    /// <summary>
    /// The plain explanation when a major pin excludes every version the
    /// requirement itself allows - for example a build that requires
    /// PostgreSQL 18 while the machine's cluster belongs to 17.
    /// </summary>
    private static string MajorOutsideRequirement(ComponentRequirement requirement, int major)
    {
        return
            $"this build accepts {requirement.Id} {requirement.Range}, but the local data directory belongs to " +
            $"major {major}. A data directory only opens with the major that created it, and EnJiin never switches " +
            "major versions automatically: download a matching " + major +
            ".x version, point EnJiin at one, or move the data with the database upgrade flow " +
            "('EnJiin database upgrade-plan' prints the verified, reversible steps).";
    }

    /// <summary>
    /// Selects the artefact to download for a requirement: the best
    /// catalog version in range for the current platform.
    /// </summary>
    /// <param name="requirement">The requirement from the manifest.</param>
    /// <param name="catalogEntry">The matching catalog entry.</param>
    /// <param name="requiredMajor">When set, only this major version is downloaded - a stateful component never changes major through an automatic download.</param>
    /// <param name="runtimeIdentifier">The machine's runtime identifier; null uses the running process's.</param>
    /// <returns>The version and artefact to acquire, or null when the catalog cannot satisfy the requirement.</returns>
    public static (ComponentVersion Version, CatalogArtefact Artefact)? SelectForAcquisition(
        ComponentRequirement requirement,
        CatalogEntry catalogEntry,
        int? requiredMajor = null,
        string? runtimeIdentifier = null)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(catalogEntry);

        foreach (var version in catalogEntry.Versions.OrderByDescending(version => version.Version))
        {
            if (!requirement.Range.IsSatisfiedBy(version.Version))
            {
                continue;
            }

            if (requiredMajor is { } major && version.Version.Major != major)
            {
                continue;
            }

            var artefact = SelectArtefact(version.Artefacts, runtimeIdentifier);
            if (artefact is not null)
            {
                return (version.Version, artefact);
            }
        }

        return null;
    }

    /// <summary>
    /// Picks the artefact for the current platform: exact runtime
    /// identifier first, then any artefact of the same OS and CPU
    /// architecture (so a <c>linux-x64</c> artefact also serves a
    /// <c>linux-musl-x64</c> machine). On Apple Silicon macOS an
    /// <c>osx-x64</c> artefact also serves an <c>osx-arm64</c> machine:
    /// the only macOS PostgreSQL binaries anyone publishes are x64,
    /// and macOS runs them through Rosetta 2 - the wizard's
    /// prerequisite check names Rosetta before anything downloads.
    /// Windows and Linux never fall across architectures: the x64
    /// emulation there is unproven for a service component, so those
    /// machines fall back to discovery and offline import instead.
    /// </summary>
    /// <param name="artefacts">The available artefacts.</param>
    /// <param name="runtimeIdentifier">The machine's runtime identifier; null uses the running process's.</param>
    /// <returns>The best matching artefact, or null.</returns>
    public static CatalogArtefact? SelectArtefact(
        IReadOnlyList<CatalogArtefact> artefacts,
        string? runtimeIdentifier = null)
    {
        ArgumentNullException.ThrowIfNull(artefacts);

        var currentRid = runtimeIdentifier ?? RuntimeInformation.RuntimeIdentifier;

        var exact = artefacts.FirstOrDefault(artefact => artefact.RuntimeId == currentRid);
        if (exact is not null)
        {
            return exact;
        }

        var (os, arch) = SplitRid(currentRid);
        var sameArchitecture = artefacts.FirstOrDefault(artefact =>
        {
            var (artefactOs, artefactArch) = SplitRid(artefact.RuntimeId);
            return artefactOs == os && artefactArch == arch;
        });
        if (sameArchitecture is not null)
        {
            return sameArchitecture;
        }

        // The one cross-architecture fallback the product allows: an
        // x64 service artefact under Rosetta 2 on Apple Silicon.
        if (os == "osx" && arch == "arm64")
        {
            return artefacts.FirstOrDefault(artefact =>
            {
                var (artefactOs, artefactArch) = SplitRid(artefact.RuntimeId);
                return artefactOs == os && artefactArch == "x64";
            });
        }

        return null;
    }

    private ResolvedComponent? ResolveExact(
        ComponentRequirement requirement,
        ComponentVersion version)
    {
        var stored = _store.Find(requirement.Id, version);
        if (stored is not null)
        {
            return FromStore(requirement.Id, stored, "Managed store, pinned version.");
        }

        return ResolveExternalAtVersion(requirement, version, null);
    }

    private ResolvedComponent? ResolveExternal(
        ComponentRequirement requirement,
        string? customDirectory,
        List<string>? probeLog = null,
        VersionRange? range = null)
    {
        var rule = GetDetectRule(requirement);
        if (rule is null)
        {
            return null;
        }

        var detected = _detector.Detect(requirement.Id, rule, range ?? requirement.Range, customDirectory, probeLog);
        if (detected is null)
        {
            return null;
        }

        var origin = customDirectory is null ? "Discovered on the system" : "Configured path";
        return new ResolvedComponent(
            requirement.Id,
            detected.Version,
            ComponentOrigin.External,
            DeriveRoot(detected.BinDirectory),
            detected.BinDirectory,
            Path.GetFileName(detected.ExecutablePath),
            $"{origin}: {detected.Note}.");
    }

    private ResolvedComponent? ResolveExternalAtVersion(
        ComponentRequirement requirement,
        ComponentVersion version,
        string? customDirectory)
    {
        var rule = GetDetectRule(requirement);
        if (rule is null)
        {
            return null;
        }

        var exactRange = VersionRange.Parse(version.ToString());
        var detected = _detector.Detect(requirement.Id, rule, exactRange, customDirectory);
        return detected is null
            ? null
            : new ResolvedComponent(
                requirement.Id,
                detected.Version,
                ComponentOrigin.External,
                DeriveRoot(detected.BinDirectory),
                detected.BinDirectory,
                Path.GetFileName(detected.ExecutablePath),
                $"Discovered on the system, pinned version: {detected.Note}.");
    }

    /// <summary>
    /// Builds a resolved component from a stored install: the root is the
    /// version directory and the bin directory is the entry point's
    /// directory inside it.
    /// </summary>
    private ResolvedComponent FromStore(
        ComponentId id,
        StoredComponent stored,
        string noteFormat)
    {
        var root = _store.GetInstallDirectory(id, stored.Version);
        var entryPointRelative = stored.EntryPoint.Replace('/', Path.DirectorySeparatorChar);
        var binDirectory = Path.GetDirectoryName(Path.Combine(root, entryPointRelative))!;
        return new ResolvedComponent(
            id,
            stored.Version,
            ComponentOrigin.Managed,
            root,
            binDirectory,
            Path.GetFileName(entryPointRelative),
            string.Format(null, noteFormat, stored.InstalledUtc));
    }

    /// <summary>
    /// Derives the install root of a discovered component from its bin
    /// directory: a directory named "bin" belongs to its parent (the
    /// standard PostgreSQL layout), anything else is its own root.
    /// </summary>
    private static string DeriveRoot(string binDirectory)
    {
        var name = Path.GetFileName(binDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(binDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))!
            : binDirectory;
    }

    /// <summary>
    /// The requirement's detection rule for the running operating system,
    /// from the embedded manifest.
    /// </summary>
    /// <param name="requirement">The requirement.</param>
    /// <returns>The rule, or null when the manifest declares none for this OS.</returns>
    internal static DetectRule? GetDetectRule(ComponentRequirement requirement)
    {
        var key = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        return requirement.Detect?.GetValueOrDefault(key);
    }

    /// <summary>
    /// Whether an artefact whose runtime identifier differs from the
    /// machine's is the Rosetta case: an x64 service artefact selected
    /// for an Apple Silicon Mac. Every other cross-identifier pair is
    /// either the same architecture with a qualifier (a
    /// <c>linux-musl-x64</c> machine with a <c>linux-x64</c> artefact -
    /// native, no note) or never selected at all.
    /// </summary>
    /// <param name="machineRid">The machine's runtime identifier.</param>
    /// <param name="artefactRid">The selected artefact's runtime identifier.</param>
    /// <returns>True when the artefact runs under Rosetta.</returns>
    public static bool RunsUnderRosetta(string machineRid, string artefactRid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(machineRid);
        ArgumentException.ThrowIfNullOrWhiteSpace(artefactRid);

        if (machineRid == artefactRid)
        {
            return false;
        }

        var (machineOs, machineArch) = SplitRid(machineRid);
        var (artefactOs, artefactArch) = SplitRid(artefactRid);
        return machineOs == "osx" && machineArch == "arm64" && artefactOs == "osx" && artefactArch == "x64";
    }

    private static (string Os, string Arch) SplitRid(string rid)
    {
        // Runtime identifiers are os[-qualifier]*-arch, for example
        // linux-musl-x64 or win-x64: the first segment is the OS, the
        // last is the architecture.
        var parts = rid.Split('-');
        var os = parts.Length > 0 ? parts[0] : rid;
        var arch = parts.Length > 1 ? parts[^1] : string.Empty;
        return (os, arch);
    }
}
