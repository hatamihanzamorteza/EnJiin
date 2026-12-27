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
