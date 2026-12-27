using System.Globalization;

namespace GameStudio.Infrastructure.Database;

/// <summary>
/// Reads the facts of the managed PostgreSQL cluster's data directory
/// that data safety depends on. <c>PG_VERSION</c> - written by initdb,
/// never edited - is the single source of truth for the major version
/// that created the cluster; every later resolution and every start is
/// bound to it (ADR: major-version safety for stateful components).
/// </summary>
public static class PostgresCluster
{
    /// <summary>The cluster's data directory below a state root.</summary>
    public const string DataDirectoryRelative = "database/cluster";

    /// <summary>The file PostgreSQL writes into a data directory naming its major version.</summary>
    public const string VersionFileName = "PG_VERSION";

    /// <summary>
    /// Gets the cluster's data directory below a state root.
    /// </summary>
    /// <param name="stateRoot">The resolved state root.</param>
    /// <returns>The data directory path.</returns>
    public static string GetDataDirectory(string stateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        return Path.Combine(stateRoot, "database", "cluster");
    }

    /// <summary>
    /// Keeps the cluster's Unix-domain socket where this user can create
    /// it, whatever the distribution compiled PostgreSQL for. Two
    /// platform realities break the alternative:
    /// Debian-family builds (the apt packages, the CI runners) default
    /// their socket to <c>/var/run/postgresql</c> - a location without
    /// root the server cannot write, so it never starts; and macOS caps a
    /// socket path at 103 bytes, which a deep data directory (the macOS
    /// temp tree is long) exceeds. The socket therefore goes to
    /// <c>/tmp</c> - upstream's own default, writable on every Unix,
    /// short, and stable across directory moves. Windows has no Unix
    /// sockets and gets no line (a setting the platform does not
    /// register would stop the server).
    /// </summary>
    /// <param name="dataDirectory">A cluster data directory this product created.</param>
    public static void EnsureWritableSocketDirectory(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        const string setting = "unix_socket_directories";
        const string pinnedDirectory = "/tmp";
        var pinned = $"{setting} = '{pinnedDirectory}'";
        var configurationPath = Path.Combine(dataDirectory, "postgresql.conf");
        if (!File.Exists(configurationPath))
        {
            return;
        }

        // initdb's fresh configuration carries the setting as a
        // COMMENTED sample line ("#unix_socket_directories = ..."): a
        // plain text search would always find it and never write the
        // pin. Only a line that actually sets the parameter counts -
        // and only the pinned directory stays.
        var lines = File.ReadAllLines(configurationPath);
        var active = lines.Where(
            line => line.TrimStart().StartsWith(setting, StringComparison.Ordinal)).ToList();
        if (active.Count == 1 && active[0].Trim() == pinned)
        {
            return;
        }

        var kept = lines.Where(
            line => !line.TrimStart().StartsWith(setting, StringComparison.Ordinal)).ToList();
        kept.Add(string.Empty);
        kept.Add("# Added by EnJiin: keep the Unix socket short and writable.");
        kept.Add(pinned);
        File.WriteAllLines(configurationPath, kept);
    }

    /// <summary>
    /// Reads the major version the cluster's data directory was created
    /// with, from <c>PG_VERSION</c>.
    /// </summary>
    /// <param name="dataDirectory">The cluster data directory.</param>
    /// <returns>The major version, or null when no cluster exists there or the file is unreadable.</returns>
    public static int? TryReadMajor(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        try
        {
            var path = Path.Combine(dataDirectory, VersionFileName);
            if (!File.Exists(path))
            {
                return null;
            }

            var text = File.ReadAllText(path).Trim();
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
                && major > 0
                ? major
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable PG_VERSION is treated as an unreadable
            // cluster: the caller explains and asks, never guesses.
            return null;
        }
    }
}
