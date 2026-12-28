using System.Data.Common;
using GameStudio.UI.Services;
using Npgsql;

namespace GameStudio.Desktop.FirstRun;

/// <summary>
/// The production external-database test: opens a real connection to
/// the candidate server with a bounded timeout, so the first-run
/// wizard only ever accepts a connection string that works. Failures
/// return plain language for the step; the connection string itself is
/// never repeated back to the user or written anywhere.
/// </summary>
public sealed class NpgsqlExternalDatabaseTester : IExternalDatabaseTester
{
    private readonly TimeSpan _timeout;

    /// <summary>
    /// Initializes the tester with the default timeout.
    /// </summary>
    public NpgsqlExternalDatabaseTester()
        : this(TimeSpan.FromSeconds(10))
    {
    }

    /// <summary>
    /// Initializes the tester with an explicit timeout, for tests.
    /// </summary>
    /// <param name="timeout">How long to wait for the server before giving up.</param>
    public NpgsqlExternalDatabaseTester(TimeSpan timeout)
    {
        _timeout = timeout;
    }

    /// <inheritdoc />
    public async Task<string?> TestAsync(string connectionString, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_timeout);

            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync(timeout.Token).ConfigureAwait(false);
            return null;
        }
        catch (ArgumentException ex)
        {
            return "The connection string is not valid. " + ex.Message;
        }
        catch (DbException ex)
        {
            return "The server refused the connection: " + ex.Message +
                " Check the host, port, database name, user and password.";
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return $"The server did not answer within {_timeout.TotalSeconds:0} seconds. " +
                "Check the host and port, and that the server accepts your connections.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            return "The connection string is not valid: " + ex.Message;
        }
    }
}
