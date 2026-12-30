using System.Runtime.InteropServices;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Scanning;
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
/// <param name="Scan">The structured scan the report was built from, so hosts can show "Where I looked".</param>
public sealed record ComponentResolution(
    ResolvedComponent? Component,
    string? Report,
    ScanReport? Scan = null);

/// <summary>
/// Probes the machine for components that are already installed, and
/// reports everything it looked at. The production implementation
/// (<see cref="SystemComponentDetector"/> and
/// <see cref="ComponentScanner"/>) scans registry views, environment
/// variables, well-known folders, package-manager locations, drive
/// roots and the PATH; hosts and tests may substitute their own.
/// </summary>
public interface ISystemComponentDetector
{
    /// <summary>
    /// Scans the machine for installed components and returns the full
    /// report: every location probed, and every installation found with
    /// its fit.
    /// </summary>
    /// <param name="id">The component identifier, for the report.</param>
    /// <param name="rule">The detection rule from the requirements manifest.</param>
    /// <param name="range">The versions the application accepts.</param>
    /// <param name="customDirectory">A user-chosen directory probed before the system locations.</param>
    /// <param name="requiredMajor">When set, the major of the local data directory: installations of another major are reported as <see cref="InstallationFit.DifferentMajorThanData"/> (ADR 0014).</param>
    /// <param name="rememberedDirectories">Directories the user chose in earlier sessions, probed after the user-chosen directory.</param>
    /// <returns>The scan report, never null (an unscannable machine yields an empty report).</returns>
    ScanReport Scan(
        ComponentId id,
        DetectRule rule,
        VersionRange range,
        string? customDirectory,
        int? requiredMajor = null,
        IReadOnlyList<string>? rememberedDirectories = null);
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
/// The production detector: a thin selection over the
/// <see cref="ComponentScanner"/> report. Candidate directories come
/// from the user-chosen directory, the rule's path candidates
/// (registry, environment variables, version-folder wildcards,
/// package-manager locations, drive roots) and the system PATH, in that
/// order, and every candidate is recorded - including the ones that
/// matched nothing, which is what makes the not-found messages
/// truthful. The user-chosen directory accepts both an install root
/// (the executable in its <c>bin</c> subdirectory) and the bin
/// directory itself, matching what the recovery window tells users to
/// enter.
/// </summary>
public sealed class SystemComponentDetector : ISystemComponentDetector
{
    private readonly ComponentScanner _scanner;

    /// <summary>
    /// Initializes the detector.
    /// </summary>
    /// <param name="processRunner">Runs version probes.</param>
    /// <param name="expander">Expands path candidates; null uses environment variables and wildcards without registry lookups.</param>
    public SystemComponentDetector(IProcessRunner processRunner, IPathCandidateExpander? expander = null)
    {
        _scanner = new ComponentScanner(processRunner, expander);
    }

    /// <summary>
    /// Initializes the detector over an existing scanner.
    /// </summary>
    /// <param name="scanner">The scanner that probes the machine.</param>
    public SystemComponentDetector(ComponentScanner scanner)
    {
        _scanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
    }

    /// <summary>
    /// The underlying scanner, for callers that need the full report and
    /// not just the winner.
    /// </summary>
    public ComponentScanner Scanner => _scanner;

    /// <inheritdoc />
    public ScanReport Scan(
        ComponentId id,
        DetectRule rule,
        VersionRange range,
        string? customDirectory,
        int? requiredMajor = null,
        IReadOnlyList<string>? rememberedDirectories = null)
    {
        ArgumentNullException.ThrowIfNull(rule);

        return _scanner.Scan(
            id.Value, rule, range, requiredMajor, customDirectory, rememberedDirectories);
    }

    /// <summary>
    /// Picks the winner from a scan report: in the user-chosen
    /// directory the first usable installation wins (an explicit
    /// instruction), in the system search the highest usable version
    /// wins, so a machine with PostgreSQL 16 and 17 installed reuses 17.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="report">The scan report to select from.</param>
    /// <param name="customDirectory">The user-chosen directory the scan was limited to, or null for a system search.</param>
    /// <returns>The detected installation, or null when nothing usable was found.</returns>
    public static DetectedComponent? Select(
        ComponentId id,
        ScanReport report,
        string? customDirectory)
    {
        var usable = report.Installations.Where(i => i.Fit == InstallationFit.Usable).ToList();
        var chosen = customDirectory is null
            ? usable.OrderByDescending(i => i.SemanticVersion).FirstOrDefault()
            : usable.FirstOrDefault();
        if (chosen is null || chosen.SemanticVersion is null)
        {
            return null;
        }

        var provenance = string.IsNullOrWhiteSpace(customDirectory) ? "discovery" : "configured directory";
        var note = $"version {chosen.SemanticVersion} at {chosen.ExecutablePath} (via {provenance})";

        // The system search also names the installations that did not
        // win, so the provenance note answers "why this one?".
        if (customDirectory is null && usable.Count > 1)
        {
            var others = usable
                .Where(i => !ReferenceEquals(i, chosen))
                .Select(i => i.Version)
                .ToList();
            if (others.Count > 0)
            {
                note += $"; the highest of the {usable.Count} matching installations (also found: {string.Join(", ", others)})";
            }
        }

        return new DetectedComponent(
            chosen.SemanticVersion,
            Path.GetDirectoryName(chosen.ExecutablePath)!,
            chosen.ExecutablePath,
            note);
    }
}

/// <summary>
/// Decides where each required component comes from, in a fixed
/// precedence order: machine-policy pin, then the user-chosen path, then
/// the managed store, then system discovery. Only when all four miss
/// does the caller need to acquire. The resolver is pure logic over its
/// inputs; every precedence combination is unit-testable. Detection
/// rules come from the requirement itself (the embedded manifest), so
/// resolution works offline, before any catalog exists; the catalog is
/// consulted only when something must be downloaded. Every miss is
/// reported with the structured scan that backs it, and the report
/// text is built from what was actually probed - an empty search can
/// only say the rule is missing when the manifest truly declares no
/// rule for this operating system.
/// </summary>
public sealed class ComponentResolver
{
    private readonly ManagedComponentStore _store;
    private readonly ISystemComponentDetector _detector;

    /// <summary>
    /// Initializes the resolver.
    /// </summary>
    /// <param name="store">The managed component store.</param>
    /// <param name="detector">The machine scan that probes for installed components.</param>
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
            var userRule = GetDetectRule(requirement);
            if (userRule is null)
            {
                return new ComponentResolution(
                    null,
                    SystemSearchFoundNothing(requirement, new ScanReport(requirement.Id.Value, [], []), requiredMajor));
            }

            var scan = _detector.Scan(requirement.Id, userRule, effectiveRange, userPath, requiredMajor);
            if (SystemComponentDetector.Select(requirement.Id, scan, userPath) is { } external)
            {
                return new ComponentResolution(
                    FromDetected(requirement, external, "Configured path"), null, scan);
            }

            return new ComponentResolution(
                null,
                UserPathFoundNothing(requirement, userPath, scan, requiredMajor),
                scan);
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
        var discoveryRule = GetDetectRule(requirement);
        var report = discoveryRule is null
            ? new ScanReport(requirement.Id.Value, [], [])
            : _detector.Scan(requirement.Id, discoveryRule, effectiveRange, null, requiredMajor);
        if (discoveryRule is not null && SystemComponentDetector.Select(requirement.Id, report, null) is { } discovered)
        {
            return new ComponentResolution(FromDetected(requirement, discovered, "Discovered on the system"), null, report);
        }

        return new ComponentResolution(null, SystemSearchFoundNothing(requirement, report, requiredMajor), report);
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
    /// The truthful not-found message for the user-chosen directory:
    /// what was looked for, what was found, and - when a major is
    /// bound - why that major is the only acceptable one.
    /// </summary>
    private static string UserPathFoundNothing(
        ComponentRequirement requirement,
        string userPath,
        ScanReport scan,
        int? requiredMajor)
    {
        var executable = GetDetectRule(requirement)?.ExecutableName ?? requirement.Id.Value;
        var body = scan.Installations.Count > 0
            ? scan.Summary
            : $"the directory contains no {executable} executable"
              + (Directory.Exists(userPath) ? string.Empty : " (the directory does not exist)");

        return
            $"the configured directory '{userPath}' contains no usable {requirement.Id}: {body}." +
            (requiredMajor is { } userMajor
                ? $" Only major {userMajor} is acceptable, because the local data directory belongs to that major."
                : string.Empty);
    }

    /// <summary>
    /// The truthful not-found message for the system search. The
    /// "no detection rule" sentence can only appear when the manifest
    /// genuinely declares no rule for this operating system; a rule with
    /// no hits always reports how many places were searched.
    /// </summary>
    private static string SystemSearchFoundNothing(ComponentRequirement requirement, ScanReport report, int? requiredMajor)
    {
        var suffix = requiredMajor is { } discoveredMajor
            ? $" Only major {discoveredMajor} is acceptable, because the local data directory belongs to that major."
            : string.Empty;

        if (GetDetectRule(requirement) is null)
        {
            return "no detection rule exists for this operating system, so the system was not searched." + suffix;
        }

        if (report.Installations.Count > 0)
        {
            return $"the system search found {report.Installations.Count} {requirement.Id} installation(s), " +
                $"none usable: {report.Summary}." + suffix;
        }

        return $"no {requirement.Id} installation was found in the {report.Probes.Count} locations searched " +
            "(the registry, environment variables, standard folders, package-manager locations and the PATH)." +
            suffix;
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
    /// Windows ARM64 also runs an x64 artefact, through the OS's
    /// built-in x64 emulation. Linux never falls across architectures:
    /// the x64 emulation there is unproven for a service component, so
    /// those machines fall back to discovery and offline import instead.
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

        // The cross-architecture fallbacks the product allows: an x64
        // service artefact under Rosetta 2 on Apple Silicon, and an x64
        // artefact under the built-in x64 emulation on Windows ARM64.
        // Both are noted wherever the download is offered.
        if (os is "osx" or "win" && arch == "arm64")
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

    /// <summary>
    /// Builds a resolved external component from a scan winner.
    /// </summary>
    private static ResolvedComponent FromDetected(
        ComponentRequirement requirement,
        DetectedComponent detected,
        string origin)
    {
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
        var scan = _detector.Scan(requirement.Id, rule, exactRange, customDirectory);
        if (SystemComponentDetector.Select(requirement.Id, scan, customDirectory) is not { } detected)
        {
            return null;
        }

        return FromDetected(requirement, detected, "Discovered on the system, pinned version");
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
    /// <summary>
    /// The requirement's detection rule for the running operating system,
    /// from the embedded manifest; the same rule drives the machine scan.
    /// </summary>
    /// <param name="requirement">The requirement.</param>
    /// <returns>The rule, or null when the manifest declares none for this OS.</returns>
    public static DetectRule? GetDetectRule(ComponentRequirement requirement)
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

    /// <summary>
    /// Whether an artefact whose runtime identifier differs from the
    /// machine's runs under an architecture translation layer: Rosetta 2
    /// on Apple Silicon (macOS) or the built-in x64 emulation on
    /// Windows ARM64.
    /// </summary>
    /// <param name="machineRid">The machine's runtime identifier.</param>
    /// <param name="artefactRid">The selected artefact's runtime identifier.</param>
    /// <returns>True when the artefact runs translated.</returns>
    public static bool RunsTranslated(string machineRid, string artefactRid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(machineRid);
        ArgumentException.ThrowIfNullOrWhiteSpace(artefactRid);

        if (machineRid == artefactRid)
        {
            return false;
        }

        var (machineOs, machineArch) = SplitRid(machineRid);
        var (artefactOs, artefactArch) = SplitRid(artefactRid);
        return machineArch == "arm64"
            && artefactArch == "x64"
            && machineOs == artefactOs
            && machineOs is "osx" or "win";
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
