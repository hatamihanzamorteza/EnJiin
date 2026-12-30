using System.Runtime.InteropServices;
using GameStudio.Components.Catalog;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Platform.Processes;

namespace GameStudio.Components.Scanning;

/// <summary>
/// The structured machine scan for one requirement. Where
/// <see cref="GameStudio.Components.Resolution.SystemComponentDetector"/>
/// picks the best installation, the scanner records everything it
/// looked at: every registry key, every environment variable, every
/// folder pattern (including the ones that matched nothing), the
/// PATH, remembered user-chosen folders and a user-chosen folder, and
/// every installation that was found with its fit (usable, too old,
/// too new, a different major than the data, or not runnable). The
/// resulting <see cref="ScanReport"/> is the single source the wizard,
/// the resolver's messages and the <c>components scan</c> command all
/// show, so the three can never disagree.
///
/// The detector consumes this scanner; there is one probe
/// implementation, not two.
/// </summary>
public sealed class ComponentScanner
{
    private readonly IProcessRunner _processRunner;
    private readonly IPathCandidateExpander _expander;

    /// <summary>
    /// Initializes the scanner.
    /// </summary>
    /// <param name="processRunner">Runs version probes.</param>
    /// <param name="expander">Expands path candidates (environment variables, wildcards, registry, drives); null uses the default without registry lookups.</param>
    public ComponentScanner(IProcessRunner processRunner, IPathCandidateExpander? expander = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _expander = expander ?? new GameStudio.Components.Resolution.PathCandidateExpander();
    }

    /// <summary>
    /// Scans the machine for one requirement. The scan is read-only: it
    /// runs <c>--version</c> probes and nothing else, and it never
    /// changes anything on the machine.
    /// </summary>
    /// <param name="id">The component identifier, for the report.</param>
    /// <param name="rule">The detection rule for this operating system, from the requirements manifest. A null rule produces an empty report; the caller decides what that means.</param>
    /// <param name="range">The versions this build accepts.</param>
    /// <param name="requiredMajor">When set, the major of the local data directory: installations of another major are reported as <see cref="InstallationFit.DifferentMajorThanData"/> (ADR 0014).</param>
    /// <param name="customDirectory">A user-chosen directory probed first, when set.</param>
    /// <param name="rememberedDirectories">Directories the user chose in an earlier session, probed after the user-chosen directory.</param>
    /// <param name="environment">Reads environment variables; defaults to the process environment. Injectable so tests are deterministic.</param>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The full report of the scan.</returns>
    public async Task<ScanReport> ScanAsync(
        string id,
        DetectRule? rule,
        VersionRange range,
        int? requiredMajor = null,
        string? customDirectory = null,
        IReadOnlyList<string>? rememberedDirectories = null,
        Func<string, string?>? environment = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(range);
        environment ??= Environment.GetEnvironmentVariable;

        var probes = new List<ScanProbe>();
        var installations = new List<ScannedInstallation>();
        var seen = new HashSet<string>(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal);

        var executableName = rule is null ? null : GetExecutableName(rule.ExecutableName);

        // Phase 1: the user-chosen directory - an explicit instruction.
        if (executableName is not null && !string.IsNullOrWhiteSpace(customDirectory))
        {
            await ProbeDirectoryAsync(
                customDirectory, executableName, rule!, range, requiredMajor,
                "user-chosen", probes, installations, seen, cancellationToken).ConfigureAwait(false);
        }

        // Phase 2: directories the user chose in an earlier session,
        // remembered by the host.
        if (executableName is not null && rememberedDirectories is not null)
        {
            foreach (var remembered in rememberedDirectories)
            {
                if (string.IsNullOrWhiteSpace(remembered))
                {
                    continue;
                }

                await ProbeDirectoryAsync(
                    remembered, executableName, rule!, range, requiredMajor,
                    "remembered", probes, installations, seen, cancellationToken).ConfigureAwait(false);
            }
        }

        if (executableName is not null && rule is not null)
        {
            // Phase 3: environment variables the rule names (PGBIN,
            // PGHOME, PGROOT ...). Set or unset, each is reported.
            foreach (var variable in rule.EnvironmentVariables ?? [])
            {
                var value = environment(variable);
                if (string.IsNullOrWhiteSpace(value))
                {
                    probes.Add(new ScanProbe("environment", variable, "not set"));
                    continue;
                }

                await ProbeDirectoryAsync(
                    value, executableName, rule, range, requiredMajor,
                    "environment", probes, installations, seen, cancellationToken,
                    $"${variable}={value}").ConfigureAwait(false);
            }

            // Phase 4: the rule's path candidates - registry lookups,
            // well-known folders, package-manager locations, drive
            // roots, in declaration order.
            foreach (var template in rule.PathCandidates)
            {
                if (string.IsNullOrWhiteSpace(template))
                {
                    continue;
                }

                if (template.StartsWith("registry:", StringComparison.OrdinalIgnoreCase))
                {
                    var componentKey = template["registry:".Length..].Trim();
                    foreach (var root in _expander.Expand(template))
                    {
                        await ProbeDirectoryAsync(
                            root, executableName, rule, range, requiredMajor,
                            "registry", probes, installations, seen, cancellationToken).ConfigureAwait(false);
                    }

                    if (_expander.Expand(template).Count == 0)
                    {
                        probes.Add(new ScanProbe("registry", template, "no installation recorded"));
                    }

                    continue;
                }

                var expansions = _expander.Expand(template);
                if (expansions.Count == 0)
                {
                    // The pattern contains a variable that is not set on
                    // this machine, or the folder pattern matched
                    // nothing. Both are normal, and both are reported.
                    probes.Add(new ScanProbe("folder", template, "no match"));
                    continue;
                }

                foreach (var directory in expansions)
                {
                    await ProbeDirectoryAsync(
                        directory, executableName, rule, range, requiredMajor,
                        "folder", probes, installations, seen, cancellationToken).ConfigureAwait(false);
                }
            }

            // Phase 5: the system PATH, last.
            var path = environment("PATH") ?? string.Empty;
            foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var candidate = Path.Combine(directory, executableName);
                if (File.Exists(candidate))
                {
                    await ProbeExecutableAsync(
                        candidate, rule, range, requiredMajor, "path",
                        probes, installations, seen, cancellationToken).ConfigureAwait(false);
                }
            }

            probes.Add(new ScanProbe("path", "PATH", $"{path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Length} directories searched"));
        }

        return new ScanReport(id, probes, installations);
    }

    /// <summary>
    /// Synchronous scan for callers that are themselves synchronous
    /// (the resolver). The process probes are the same; only the
    /// awaiting style differs.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="rule">The detection rule, or null.</param>
    /// <param name="range">The accepted versions.</param>
    /// <param name="requiredMajor">The data directory's major, when bound.</param>
    /// <param name="customDirectory">A user-chosen directory, when set.</param>
    /// <param name="rememberedDirectories">Remembered user-chosen directories.</param>
    /// <param name="environment">Reads environment variables; defaults to the process environment.</param>
    /// <returns>The full report of the scan.</returns>
    public ScanReport Scan(
        string id,
        DetectRule? rule,
        VersionRange range,
        int? requiredMajor = null,
        string? customDirectory = null,
        IReadOnlyList<string>? rememberedDirectories = null,
        Func<string, string?>? environment = null)
    {
        return ScanAsync(id, rule, range, requiredMajor, customDirectory, rememberedDirectories, environment)
            .GetAwaiter().GetResult();
    }

    private async Task ProbeDirectoryAsync(
        string directory,
        string executableName,
        DetectRule rule,
        VersionRange range,
        int? requiredMajor,
        string kind,
        List<ScanProbe> probes,
        List<ScannedInstallation> installations,
        HashSet<string> seen,
        CancellationToken cancellationToken,
        string? locationDetail = null)
    {
        var location = string.IsNullOrWhiteSpace(locationDetail) ? directory : locationDetail;
        if (!Directory.Exists(directory))
        {
            probes.Add(new ScanProbe(kind, location, "not found"));
            return;
        }

        var anyExecutable = false;
        foreach (var variant in VariantPaths(directory, executableName))
        {
            if (File.Exists(variant))
            {
                anyExecutable = true;
                await ProbeExecutableAsync(
                    variant, rule, range, requiredMajor, kind, probes, installations, seen, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        if (!anyExecutable)
        {
            probes.Add(new ScanProbe(kind, location, "no executable",
                $"looked for {executableName} and {executableName} in a 'bin' subdirectory"));
        }
    }

    private async Task ProbeExecutableAsync(
        string candidate,
        DetectRule rule,
        VersionRange range,
        int? requiredMajor,
        string kind,
        List<ScanProbe> probes,
        List<ScannedInstallation> installations,
        HashSet<string> seen,
        CancellationToken cancellationToken)
    {
        if (!seen.Add(Path.GetFullPath(candidate)))
        {
            return;
        }

        var version = await RunProbeAsync(candidate, rule, cancellationToken).ConfigureAwait(false);
        if (version is null)
        {
            probes.Add(new ScanProbe(kind, candidate, "did not run",
                "wrong architecture or damaged installation are the usual causes"));
            installations.Add(new ScannedInstallation(
                candidate,
                null,
                InstallationFit.NotRunnable,
                "found but did not run (wrong architecture or damaged installation)",
                ArchitectureNote(candidate),
                kind));
            return;
        }

        var (fit, reason) = Classify(version, range, requiredMajor);
        probes.Add(new ScanProbe(kind, candidate, $"version {version}", reason));
        installations.Add(new ScannedInstallation(candidate, version, fit, reason, ArchitectureNote(candidate), kind));
    }

    /// <summary>
    /// Runs the executable's version probe and extracts the version,
    /// or null when it does not run or prints nothing recognizable.
    /// </summary>
    private async Task<ComponentVersion?> RunProbeAsync(string candidate, DetectRule rule, CancellationToken cancellationToken)
    {
        ProcessResult result;
        try
        {
            result = await _processRunner.RunAsync(candidate, rule.VersionArguments, TimeSpan.FromSeconds(15), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            return null;
        }

        if (!result.Succeeded)
        {
            return null;
        }

        var regex = rule.CompileVersionRegex();
        if (regex is null)
        {
            return null;
        }

        var match = regex.Match(result.StandardOutput + Environment.NewLine + result.StandardError);
        if (!match.Success || match.Groups.Count < 2)
        {
            return null;
        }

        return ComponentVersion.TryParseLoose(match.Groups[1].Value, out var version) ? version : null;
    }

    /// <summary>
    /// Decides how one found version relates to the requirement.
    /// The data-safety major pin outranks range fit (ADR 0014).
    /// </summary>
    private static (InstallationFit Fit, string Reason) Classify(
        ComponentVersion version,
        VersionRange range,
        int? requiredMajor)
    {
        if (requiredMajor is { } major && version.Major != major)
        {
            return (InstallationFit.DifferentMajorThanData,
                $"major {version.Major}, but the local data directory belongs to major {major}");
        }

        if (range.IsSatisfiedBy(version))
        {
            return (InstallationFit.Usable, $"version {version} is inside the required range {range}");
        }

        var below = range.Minimum is { } minimum && version.CompareTo(minimum) < 0;
        return below
            ? (InstallationFit.TooOld, $"version {version} is older than the required range {range}")
            : (InstallationFit.TooNew, $"version {version} is newer than the required range {range}");
    }

    /// <summary>
    /// The architecture note for an executable that differs from the
    /// running process: a PE file read, no execution needed.
    /// </summary>
    private static string? ArchitectureNote(string candidate)
    {
        try
        {
            var machine = ReadPortableExecutableMachine(candidate);
            if (machine is null)
            {
                return null;
            }

            var processArchitecture = RuntimeInformation.ProcessArchitecture;
            return (machine, processArchitecture) switch
            {
                (0x8664, Architecture.Arm64) => "x64 binary running under emulation on this ARM64 system",
                (0xAA64, Architecture.X64 or Architecture.X86) => "ARM64 binary on an x64 system",
                (0x014C, Architecture.Arm64) => "x86 binary running under emulation on this ARM64 system",
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the machine type of a PE executable (a file read; the
    /// binary is not run). Returns null for non-PE files, including
    /// macOS and Linux binaries, whose architecture the scan does not
    /// determine.
    /// </summary>
    /// <param name="path">The executable.</param>
    /// <returns>The PE machine type, or null when the file is not a PE executable.</returns>
    internal static ushort? ReadPortableExecutableMachine(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64, useAsync: false);
        using var reader = new BinaryReader(stream);

        if (stream.Length < 64 || reader.ReadUInt16() != 0x5A4D)
        {
            return null;
        }

        stream.Seek(0x3C, SeekOrigin.Begin);
        var peHeaderOffset = reader.ReadInt32();
        if (peHeaderOffset <= 0 || stream.Length < peHeaderOffset + 6)
        {
            return null;
        }

        stream.Seek(peHeaderOffset, SeekOrigin.Begin);
        if (reader.ReadUInt32() != 0x00004550)
        {
            return null;
        }

        return reader.ReadUInt16();
    }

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
