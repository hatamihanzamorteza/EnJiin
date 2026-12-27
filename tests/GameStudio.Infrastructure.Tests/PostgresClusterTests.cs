using GameStudio.Infrastructure.Database;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The cluster data-directory helper's rules. The socket-directory
/// pin exists for two platform realities: Debian-family PostgreSQL
/// builds (the apt packages, the CI runners) default their Unix socket
/// to a root-only directory, and macOS caps a socket path at 103
/// bytes, which a deep data directory exceeds - the first run of the
/// real-postgres proofs on ubuntu failed on the first, on macOS on the
/// second.
/// </summary>
public sealed class PostgresClusterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-cluster-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void The_data_directory_lives_below_the_state_root()
    {
        var expected = Path.Combine(_root, "database", "cluster");
        Assert.Equal(expected, PostgresCluster.GetDataDirectory(_root));
    }

    [Theory]
    [InlineData("17", 17)]
    [InlineData("16", 16)]
    public void The_major_is_read_from_the_version_file(string written, int expected)
    {
        Directory.CreateDirectory(PostgresCluster.GetDataDirectory(_root));
        File.WriteAllText(
            Path.Combine(PostgresCluster.GetDataDirectory(_root), PostgresCluster.VersionFileName),
            written);

        Assert.Equal(expected, PostgresCluster.TryReadMajor(PostgresCluster.GetDataDirectory(_root)));
    }

    [Fact]
    public void A_missing_cluster_reports_no_major()
    {
        Assert.Null(PostgresCluster.TryReadMajor(PostgresCluster.GetDataDirectory(_root)));
    }

    [Fact]
    public void The_socket_is_pinned_to_a_short_writable_directory()
    {
        var dataDirectory = PostgresCluster.GetDataDirectory(_root);
        Directory.CreateDirectory(dataDirectory);
        var configuration = Path.Combine(dataDirectory, "postgresql.conf");
        File.WriteAllText(configuration, "# the cluster\n");

        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);

        var text = File.ReadAllText(configuration);
        if (OperatingSystem.IsWindows())
        {
            // No Unix sockets on Windows, so no line: a setting the
            // platform does not register would stop the server.
            Assert.DoesNotContain("unix_socket_directories", text, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("unix_socket_directories = '/tmp'", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_commented_sample_line_does_not_stop_the_pin()
    {
        // initdb's fresh postgresql.conf carries the setting commented
        // out with the distribution's default ("/var/run/postgresql" on
        // the Debian family - unwritable without root). A plain text
        // search for the setting's name would always find the comment
        // and never write anything.
        var dataDirectory = PostgresCluster.GetDataDirectory(_root);
        Directory.CreateDirectory(dataDirectory);
        var configuration = Path.Combine(dataDirectory, "postgresql.conf");
        File.WriteAllText(
            configuration,
            "# the cluster\n#unix_socket_directories = '/var/run/postgresql'\n");

        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);

        if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain(
                "\nunix_socket_directories =",
                File.ReadAllText(configuration),
                StringComparison.Ordinal);
        }
        else
        {
            var text = File.ReadAllText(configuration);
            Assert.Contains("unix_socket_directories = '/tmp'", text, StringComparison.Ordinal);
            Assert.Contains("#unix_socket_directories", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_stale_pin_pointing_elsewhere_is_re_written()
    {
        // A configuration pinned to some other directory (an older
        // layout, a directory that moved) must be re-pinned, not
        // trusted: a stale socket directory is as fatal as none.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var dataDirectory = PostgresCluster.GetDataDirectory(_root);
        Directory.CreateDirectory(dataDirectory);
        var configuration = Path.Combine(dataDirectory, "postgresql.conf");
        File.WriteAllText(
            configuration,
            $"# the cluster\nunix_socket_directories = '{dataDirectory}'\n");

        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);

        var text = File.ReadAllText(configuration);
        Assert.Contains("unix_socket_directories = '/tmp'", text, StringComparison.Ordinal);
        Assert.DoesNotContain($"unix_socket_directories = '{dataDirectory}'", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_socket_directory_is_written_once_not_per_start()
    {
        var dataDirectory = PostgresCluster.GetDataDirectory(_root);
        Directory.CreateDirectory(dataDirectory);
        var configuration = Path.Combine(dataDirectory, "postgresql.conf");
        File.WriteAllText(configuration, "# the cluster\n");

        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);
        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);

        var count = File.ReadAllText(configuration)
            .Split("unix_socket_directories", StringSplitOptions.RemoveEmptyEntries).Length - 1;
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal(0, count);
        }
        else
        {
            Assert.Equal(1, count);
        }
    }

    [Fact]
    public void A_cluster_without_a_configuration_is_left_alone()
    {
        var dataDirectory = PostgresCluster.GetDataDirectory(_root);
        Directory.CreateDirectory(dataDirectory);

        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);

        Assert.False(File.Exists(Path.Combine(dataDirectory, "postgresql.conf")));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Temp leftovers are acceptable in a test run.
        }
    }
}
