using System.Text.RegularExpressions;

namespace GameStudio.Components.Resolution;

/// <summary>
/// Expands one detect-rule path candidate into the concrete directories to
/// probe. A candidate can be a plain path (<c>C:\PostgreSQL</c>), contain
/// environment variables (<c>%ProgramFiles%\PostgreSQL</c>,
/// <c>$HOME/Applications</c>, <c>${PG_ROOT}</c>), contain wildcards that
/// match version folders (<c>/usr/lib/postgresql/*/bin</c>), or use the
/// <c>registry:</c> scheme to ask the OS registry (Windows) where the
/// component's installer put it (<c>registry:postgresql</c>).
/// </summary>
public interface IPathCandidateExpander
{
    /// <summary>
    /// Expands one candidate.
    /// </summary>
    /// <param name="candidate">The candidate text from the detect rule.</param>
    /// <returns>The concrete directories; empty when nothing matches.</returns>
    IReadOnlyList<string> Expand(string candidate);
}

/// <summary>
/// Reads the machine's registry for component installations. Only Windows
/// has an implementation (the EDB PostgreSQL installer records every
/// installation under <c>HKLM\SOFTWARE\PostgreSQL\Installations</c>); other
/// operating systems answer nothing. Tests provide fakes.
/// </summary>
public interface IRegistryLookup
{
    /// <summary>
    /// Finds the install roots recorded by the component's installer.
    /// </summary>
    /// <param name="componentKey">The registry component key, for example <c>postgresql</c>.</param>
    /// <returns>The installation records found, empty when none.</returns>
    IReadOnlyList<RegistryInstallation> FindInstallations(string componentKey);
}

/// <summary>
/// One installation found through the registry.
/// </summary>
/// <param name="Root">The install root directory, as recorded by the installer.</param>
/// <param name="VersionText">The version string recorded by the installer, when present.</param>
/// <param name="Source">The registry key the record came from, for provenance notes.</param>
public sealed record RegistryInstallation(string Root, string? VersionText, string Source);

/// <summary>
/// The production expander: environment variables, version-folder
/// wildcards and registry lookups. Pure file system and environment use,
/// so it stays in the component library; the registry lookup is injected
/// because Windows registry access needs a package the component library
/// must not take.
/// </summary>
public sealed partial class PathCandidateExpander : IPathCandidateExpander
{
    private readonly IRegistryLookup? _registry;

    /// <summary>
    /// Initializes the expander.
    /// </summary>
    /// <param name="registry">The optional registry lookup for <c>registry:</c> candidates.</param>
    public PathCandidateExpander(IRegistryLookup? registry = null)
    {
        _registry = registry;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Expand(string candidate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(candidate);

        if (candidate.StartsWith("registry:", StringComparison.OrdinalIgnoreCase))
        {
            return _registry is null
                ? []
                : _registry.FindInstallations(candidate["registry:".Length..].Trim())
                    .Where(record => !string.IsNullOrWhiteSpace(record.Root))
                    .Select(record => record.Root)
                    .ToList();
        }

        // "drives:<sub-path>" fans the rest of the path out over every
        // fixed drive's root, so "drives:PostgreSQL\*\bin" probes
        // C:\PostgreSQL\*\bin, D:\PostgreSQL\*\bin, ... A machine with
        // PostgreSQL on a second drive is found without hard-coding
        // drive letters.
        if (candidate.StartsWith("drives:", StringComparison.OrdinalIgnoreCase))
        {
            var rest = candidate["drives:".Length..].Trim();
            if (rest.Length == 0)
            {
                return [];
            }

            var expanded = new List<string>();
            foreach (var root in FixedDriveRoots())
            {
                expanded.AddRange(GlobDirectories(Path.Combine(root, rest)));
            }

            return expanded;
        }

        var expandedValue = ExpandEnvironmentVariables(candidate);
        if (expandedValue.Length == 0)
        {
            // The variable is not set on this machine; the candidate is
            // silently dropped, which is normal for discovery.
            return [];
        }

        return GlobDirectories(expandedValue);
    }

    /// <summary>
    /// The root directories of this machine's fixed drives (CD-ROMs,
    /// network drives and removable drives are skipped - they are slow
    /// and absent most of the time).
    /// </summary>
    /// <returns>The drive roots, for example <c>C:\</c>.</returns>
    private static IReadOnlyList<string> FixedDriveRoots()
    {
        var roots = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed)
                {
                    roots.Add(drive.RootDirectory.FullName);
                }
            }
            catch (IOException)
            {
                // A drive that cannot be queried is skipped.
            }
            catch (UnauthorizedAccessException)
            {
                // Same.
            }
        }

        return roots;
    }

    /// <summary>
    /// Replaces <c>%VAR%</c>, <c>${VAR}</c> and <c>$VAR</c> tokens with
    /// their environment values, Windows and Unix spellings alike.
    /// </summary>
    /// <param name="candidate">The candidate text.</param>
    /// <returns>The expanded text, or empty when a variable is unset.</returns>
    internal static string ExpandEnvironmentVariables(string candidate)
    {
        var result = WindowsVariable().Replace(
            UnixBracedVariable().Replace(
                UnixBareVariable().Replace(candidate, EvaluateBareUnixVariable),
                EvaluateBracedVariable),
            EvaluateWindowsVariable);

        // Two tokens are distinct; the regexes only replace matches, so
        // the combined check works on the original text.
        var hasWindows = WindowsVariable().IsMatch(candidate);
        var hasUnix = UnixBareVariable().IsMatch(candidate) || UnixBracedVariable().IsMatch(candidate);
        if ((hasWindows || hasUnix) && result == candidate)
        {
            // Nothing was replaced although a variable token exists: every
            // token referred to an unset variable.
            return string.Empty;
        }

        return result;
    }

    private static string EvaluateWindowsVariable(Match match)
        => Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? string.Empty;

    private static string EvaluateBracedVariable(Match match)
        => Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? string.Empty;

    private static string EvaluateBareUnixVariable(Match match)
    {
        // $/ at a segment boundary stays (drive roots); anything else is a
        // variable reference.
        if (match.Groups[1].Value.Length == 1 && char.IsPunctuation(match.Groups[1].Value[0])
            && !char.IsLetterOrDigit(match.Groups[1].Value[0]))
        {
            return match.Value;
        }

        return Environment.GetEnvironmentVariable(match.Groups[1].Value) ?? string.Empty;
    }

    /// <summary>
    /// Expands <c>*</c> and <c>?</c> path segments into the directories
    /// that exist, so <c>C:\Program Files\PostgreSQL\*\bin</c> finds every
    /// installed major version.
    /// </summary>
    /// <param name="path">A path that may contain wildcard segments.</param>
    /// <returns>The matching existing directories, longest match first.</returns>
    internal static IReadOnlyList<string> GlobDirectories(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        // Split into a rooted prefix and the remaining segments. Both
        // separators are accepted; the input is normalised to the
        // platform's.
        var normalised = path.Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);
        var segments = normalised.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return [];
        }

        var roots = new List<string>();
        var firstSegment = segments[0];

        if (normalised.StartsWith(Path.DirectorySeparatorChar) || firstSegment.EndsWith(':'))
        {
            // Absolute path: "/usr/..." or "C:\...".
            roots.Add(firstSegment.EndsWith(':')
                ? firstSegment + Path.DirectorySeparatorChar
                : Path.DirectorySeparatorChar.ToString());
        }
        else if (firstSegment == "~")
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (string.IsNullOrEmpty(home))
            {
                return [];
            }

            roots.Add(home);
            segments = segments[1..];
        }
        else
        {
            roots.Add(Environment.CurrentDirectory);
        }

        var current = roots;
        foreach (var segment in segments)
        {
            var next = new List<string>();
            foreach (var directory in current)
            {
                if (segment.Contains('*') || segment.Contains('?'))
                {
                    try
                    {
                        next.AddRange(Directory.EnumerateDirectories(directory, segment)
                            .OrderByDescending(found => found, StringComparer.FromComparison(comparison)));
                    }
                    catch (DirectoryNotFoundException)
                    {
                        // The parent does not exist; this branch ends here.
                    }
                    catch (IOException)
                    {
                        // Unreadable directories end this branch.
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Same.
                    }
                }
                else
                {
                    var combined = Path.Combine(directory, segment);
                    if (Directory.Exists(combined))
                    {
                        next.Add(combined);
                    }
                }
            }

            current = next;
            if (current.Count == 0)
            {
                return [];
            }
        }

        return current;
    }

    [GeneratedRegex("%([A-Za-z_][A-Za-z0-9_(\\)\\- ]*)%", RegexOptions.CultureInvariant)]
    private static partial Regex WindowsVariable();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex UnixBracedVariable();

    [GeneratedRegex(@"\$([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.CultureInvariant)]
    private static partial Regex UnixBareVariable();
}
