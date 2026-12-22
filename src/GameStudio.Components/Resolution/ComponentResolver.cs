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
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Version">The validated version.</param>
/// <param name="Origin">Where the component comes from.</param>
/// <param name="Path">The directory containing the component.</param>
/// <param name="EntryPoint">The main executable, relative to <paramref name="Path"/>, forward slashes.</param>
/// <param name="Note">A human-readable provenance note, for example which precedence rule matched.</param>
public sealed record ResolvedComponent(
    ComponentId Id,
    ComponentVersion Version,
    ComponentOrigin Origin,
    string Path,
    string EntryPoint,
    string Note);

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
    /// <returns>The detected version and its directory, or null.</returns>
    DetectedComponent? Detect(
        ComponentId id,
        DetectRule rule,
        VersionRange range,
        string? customDirectory);
}

/// <summary>A component found on the machine.</summary>
/// <param name="Version">The probed version.</param>
/// <param name="Directory">The directory containing the executable.</param>
/// <param name="ExecutablePath">The absolute probed executable.</param>
public sealed record DetectedComponent(
    ComponentVersion Version,
    string Directory,
    string ExecutablePath);

/// <summary>
/// The production detector: resolves the probe executable from the
/// user-chosen directory, the rule's path candidates and the PATH, runs
/// the version probe and validates the extracted version against the
/// required range.
/// </summary>
public sealed class SystemComponentDetector : ISystemComponentDetector
{
    private readonly IProcessRunner _processRunner;

    /// <summary>
    /// Initializes the detector.
    /// </summary>
    /// <param name="processRunner">Runs version probes.</param>
    public SystemComponentDetector(IProcessRunner processRunner)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
    }

    /// <inheritdoc />
    public DetectedComponent? Detect(
        ComponentId id,
        DetectRule rule,
        VersionRange range,
        string? customDirectory)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var executableName = GetExecutableName(rule.ExecutableName);
        var candidates = BuildProbeCandidates(executableName, rule.PathCandidates, customDirectory);

        foreach (var candidate in candidates)
        {
            var result = _processRunner.RunAsync(
                candidate,
                rule.VersionArguments,
                TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();

            if (!result.Succeeded)
            {
                // A probe that fails to run (wrong architecture, missing
                // runtime dependency) disqualifies this candidate.
                continue;
            }

            var version = ExtractVersion(result.StandardOutput + Environment.NewLine + result.StandardError, rule);
            if (version is null || !range.IsSatisfiedBy(version))
            {
                continue;
            }

            return new DetectedComponent(version, Path.GetDirectoryName(candidate)!, candidate);
        }

        return null;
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

    private static IEnumerable<string> BuildProbeCandidates(
        string executableName,
        IReadOnlyList<string> pathCandidates,
        string? customDirectory)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(customDirectory))
        {
            var custom = Path.Combine(customDirectory, executableName);
            if (File.Exists(custom))
            {
                seen.Add(Path.GetFullPath(custom));
                yield return custom;
            }
        }

        foreach (var candidate in pathCandidates)
        {
            var combined = Path.Combine(candidate, executableName);
            if (File.Exists(combined) && seen.Add(Path.GetFullPath(combined)))
            {
                yield return combined;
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
    /// <returns>The resolved component, or null when it must be acquired.</returns>
    public ResolvedComponent? Resolve(
        ComponentRequirement requirement,
        MachinePolicy policy,
        IReadOnlyDictionary<string, string>? userPaths)
    {
        ArgumentNullException.ThrowIfNull(requirement);

        // 1. Machine policy pin: the exact version an administrator chose.
        if (policy.PinnedComponents is { } pins
            && pins.TryGetValue(requirement.Id.Value, out var pinnedText)
            && ComponentVersion.TryParse(pinnedText, out var pinnedVersion))
        {
            var pinned = ResolveExact(requirement, pinnedVersion);
            if (pinned is not null)
            {
                return pinned with { Note = $"Pinned to {pinnedVersion} by machine policy. {pinned.Note}" };
            }

            // A pinned version that is missing must be acquired, not
            // substituted with something else that happens to be present.
            return null;
        }

        // 2. User-chosen path.
        if (userPaths is not null
            && userPaths.TryGetValue(requirement.Id.Value, out var userPath)
            && !string.IsNullOrWhiteSpace(userPath))
        {
            var external = ResolveExternal(requirement, userPath);
            if (external is not null)
            {
                return external;
            }
        }

        // 3. Managed store: the newest installed version in range.
        foreach (var stored in _store.FindAll(requirement.Id))
        {
            if (requirement.Range.IsSatisfiedBy(stored.Version)
                && Directory.Exists(_store.GetInstallDirectory(requirement.Id, stored.Version)))
            {
                return new ResolvedComponent(
                    requirement.Id,
                    stored.Version,
                    ComponentOrigin.Managed,
                    _store.GetInstallDirectory(requirement.Id, stored.Version),
                    stored.EntryPoint,
                    $"Managed store, installed {stored.InstalledUtc:yyyy-MM-dd}.");
            }
        }

        // 4. System discovery.
        return ResolveExternal(requirement, null);
    }

    /// <summary>
    /// Selects the artefact to download for a requirement: the best
    /// catalog version in range for the current platform.
    /// </summary>
    /// <param name="requirement">The requirement from the manifest.</param>
    /// <param name="catalogEntry">The matching catalog entry.</param>
    /// <returns>The version and artefact to acquire, or null when the catalog cannot satisfy the requirement.</returns>
    public static (ComponentVersion Version, CatalogArtefact Artefact)? SelectForAcquisition(
        ComponentRequirement requirement,
        CatalogEntry catalogEntry)
    {
        ArgumentNullException.ThrowIfNull(requirement);
        ArgumentNullException.ThrowIfNull(catalogEntry);

        foreach (var version in catalogEntry.Versions.OrderByDescending(version => version.Version))
        {
            if (!requirement.Range.IsSatisfiedBy(version.Version))
            {
                continue;
            }

            var artefact = SelectArtefact(version.Artefacts);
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
    /// <c>linux-musl-x64</c> machine).
    /// </summary>
    /// <param name="artefacts">The available artefacts.</param>
    /// <returns>The best matching artefact, or null.</returns>
    public static CatalogArtefact? SelectArtefact(IReadOnlyList<CatalogArtefact> artefacts)
    {
        ArgumentNullException.ThrowIfNull(artefacts);

        var currentRid = RuntimeInformation.RuntimeIdentifier;

        var exact = artefacts.FirstOrDefault(artefact => artefact.RuntimeId == currentRid);
        if (exact is not null)
        {
            return exact;
        }

        var (os, arch) = SplitRid(currentRid);
        return artefacts.FirstOrDefault(artefact =>
        {
            var (artefactOs, artefactArch) = SplitRid(artefact.RuntimeId);
            return artefactOs == os && artefactArch == arch;
        });
    }

    private ResolvedComponent? ResolveExact(
        ComponentRequirement requirement,
        ComponentVersion version)
    {
        var stored = _store.Find(requirement.Id, version);
        if (stored is not null)
        {
            return new ResolvedComponent(
                requirement.Id,
                version,
                ComponentOrigin.Managed,
                _store.GetInstallDirectory(requirement.Id, version),
                stored.EntryPoint,
                "Managed store, pinned version.");
        }

        return ResolveExternalAtVersion(requirement, version, null);
    }

    private ResolvedComponent? ResolveExternal(
        ComponentRequirement requirement,
        string? customDirectory)
    {
        var rule = GetDetectRule(requirement);
        if (rule is null)
        {
            return null;
        }

        var detected = _detector.Detect(requirement.Id, rule, requirement.Range, customDirectory);
        return detected is null
            ? null
            : new ResolvedComponent(
                requirement.Id,
                detected.Version,
                ComponentOrigin.External,
                detected.Directory,
                Path.GetFileName(detected.ExecutablePath),
                customDirectory is null ? "Discovered on the system." : $"Configured path: {customDirectory}.");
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
                detected.Directory,
                Path.GetFileName(detected.ExecutablePath),
                "Discovered on the system, pinned version.");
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
