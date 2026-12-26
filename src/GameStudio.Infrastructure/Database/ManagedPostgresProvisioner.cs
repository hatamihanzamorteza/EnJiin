using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using GameStudio.Application;
using GameStudio.Platform.Processes;

namespace GameStudio.Infrastructure.Database;

/// <summary>
/// Provisions and runs the managed local PostgreSQL cluster (mode A):
/// a private data directory under the state root, loopback-only
/// listening on a random free port, SCRAM-SHA-256 authentication with
/// random passwords, started and stopped with pg_ctl. The system
/// PostgreSQL service is never touched; the cluster belongs to the
/// application. May reuse a compatible external PostgreSQL for its
/// binaries, but always keeps its own data directory.
/// </summary>
public sealed class ManagedPostgresProvisioner : IDatabaseProvisioner
{
    private const string AdminUser = "enjiin_admin";
    private const string AppUser = "enjiin";
    private const string AppDatabase = "gamestudio";

    /// <summary>The secret key for the cluster's admin password.</summary>
    public const string AdminPasswordKey = "database-managed-admin-password";

    /// <summary>The secret key for the application user's password.</summary>
    public const string AppPasswordKey = "database-managed-app-password";

    private readonly string _stateRoot;
    private readonly Func<ComponentLocation?> _resolvePostgres;
    private readonly ISecretStore _secretStore;
    private readonly IProcessRunner _processRunner;

    private bool _startedHere;

    /// <summary>
    /// Initializes the provisioner.
    /// </summary>
    /// <param name="stateRoot">The resolved state root; the cluster lives in <c>database/cluster</c> below it.</param>
    /// <param name="resolvePostgres">Resolves the PostgreSQL component location (managed store or system discovery); null when unavailable.</param>
    /// <param name="secretStore">Stores the cluster passwords.</param>
    /// <param name="processRunner">Runs initdb, pg_ctl and psql.</param>
    public ManagedPostgresProvisioner(
        string stateRoot,
        Func<ComponentLocation?> resolvePostgres,
        ISecretStore secretStore,
        IProcessRunner processRunner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        ArgumentNullException.ThrowIfNull(resolvePostgres);
        ArgumentNullException.ThrowIfNull(secretStore);
        ArgumentNullException.ThrowIfNull(processRunner);

        _stateRoot = stateRoot;
        _resolvePostgres = resolvePostgres;
        _secretStore = secretStore;
        _processRunner = processRunner;
    }

    /// <summary>Gets the cluster data directory.</summary>
    public string DataDirectory => Path.Combine(_stateRoot, "database", "cluster");

    /// <inheritdoc />
    public async Task<ProvisionedDatabase> ProvisionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var postgres = _resolvePostgres()
            ?? throw new ProvisioningException(
                "PostgreSQL is not available for the managed database. Install it through the component settings " +
                "or point the application at an existing server in the database settings.",
                log: null);

        // ADR 0006: the location carries the bin directory explicitly;
        // appending "bin" here again would break discovered installs (the
        // double-bin bug).
        var binDirectory = postgres.BinDirectory;
        var initDb = Path.Combine(binDirectory, "initdb" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        var pgCtl = Path.Combine(binDirectory, "pg_ctl" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        var psql = Path.Combine(binDirectory, "psql" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));

        if (!File.Exists(initDb) || !File.Exists(pgCtl))
        {
            throw new ProvisioningException(
                $"'{binDirectory}' does not contain the PostgreSQL tools initdb and pg_ctl. " +
                $"Looked for '{initDb}' and '{pgCtl}'.",
                log: null);
        }

        if (!File.Exists(Path.Combine(DataDirectory, "PG_VERSION")))
        {
            await InitializeClusterAsync(initDb, cancellationToken);
        }

        var appPassword = await _secretStore.LoadAsync(AppPasswordKey) ?? NewPassword();
        var adminPassword = await _secretStore.LoadAsync(AdminPasswordKey) ?? NewPassword();

        var port = GetFreePort();

        var start = await _processRunner.RunAsync(
            pgCtl,
            ["-D", DataDirectory, "-o", $"-p {port}", "-o", "listen_addresses=127.0.0.1", "-w", "start"],
            TimeSpan.FromSeconds(60),
            cancellationToken);

        if (!start.Succeeded)
        {
            throw new ProvisioningException(
                $"The managed database failed to start on port {port}.",
                CombineOutput(start));
        }

        _startedHere = true;

        await _secretStore.SaveAsync(AppPasswordKey, appPassword);
        await _secretStore.SaveAsync(AdminPasswordKey, adminPassword);

        if (!await RoleExistsAsync(psql, port, adminPassword, cancellationToken))
        {
            await CreateApplicationRoleAsync(psql, port, adminPassword, appPassword, cancellationToken);
        }

        var connectionString =
            $"Host=127.0.0.1;Port={port};Database={AppDatabase};Username={AppUser};Password={appPassword};"
            + "Maximum Pool Size=10;Include Error Detail=true";

        return new ProvisionedDatabase(connectionString, port, DataDirectory);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (!_startedHere)
        {
            return Task.CompletedTask;
        }

        _startedHere = false;
        return StopClusterAsync(cancellationToken);
    }

    private async Task StopClusterAsync(CancellationToken cancellationToken)
    {
        var postgres = _resolvePostgres();
        if (postgres is null)
        {
            return;
        }

        var pgCtl = Path.Combine(postgres.BinDirectory, "pg_ctl" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        if (!File.Exists(pgCtl))
        {
            return;
        }

        await _processRunner.RunAsync(pgCtl, ["-D", DataDirectory, "-m", "fast", "stop"], TimeSpan.FromSeconds(30), cancellationToken);
    }

    private async Task InitializeClusterAsync(string initDb, CancellationToken cancellationToken)
    {
        var adminPassword = NewPassword();
        await _secretStore.SaveAsync(AdminPasswordKey, adminPassword);

        // The password file is deleted immediately after initdb consumes
        // it; the password itself lives in the secret store.
        var passwordFile = Path.Combine(Path.GetTempPath(), $"enjiin-initdb-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(passwordFile, adminPassword, cancellationToken);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DataDirectory)!);

            var init = await _processRunner.RunAsync(
                initDb,
                [
                    "-D", DataDirectory,
                    "-U", AdminUser,
                    "--auth-local=scram-sha-256",
                    "--auth-host=scram-sha-256",
                    "--pw-file", passwordFile,
                ],
                TimeSpan.FromSeconds(120),
                cancellationToken);

            if (!init.Succeeded)
            {
                throw new ProvisioningException(
                    "Creating the managed database cluster failed.",
                    CombineOutput(init));
            }
        }
        finally
        {
            try
            {
                File.Delete(passwordFile);
            }
            catch (IOException)
            {
                // A leftover password file in the temp directory is
                // cleaned by the OS; the password is random per cluster.
            }
        }
    }

    private async Task<bool> RoleExistsAsync(string psql, int port, string adminPassword, CancellationToken cancellationToken)
    {
        var query = $"SELECT 1 FROM pg_roles WHERE rolname='{AppUser}'";
        var result = await _processRunner.RunAsync(
            psql,
            ["-h", "127.0.0.1", "-p", port.ToString(), "-U", AdminUser, "-d", "postgres", "-tAc", query],
            TimeSpan.FromSeconds(30),
            cancellationToken,
            new Dictionary<string, string> { ["PGPASSWORD"] = adminPassword });

        if (!result.Succeeded)
        {
            // A failing probe falls through to role creation, which
            // fails loudly on a permissions problem.
            return false;
        }

        return result.StandardOutput.Trim() == "1";
    }

    private async Task CreateApplicationRoleAsync(
        string psql,
        int port,
        string adminPassword,
        string appPassword,
        CancellationToken cancellationToken)
    {
        var statements = string.Join(
            "; ",
            $"CREATE ROLE {AppUser} LOGIN PASSWORD '{appPassword}'",
            $"CREATE DATABASE {AppDatabase} OWNER {AppUser}");

        // The statements contain a password, so they run from a temporary
        // file instead of the command line, where process listings could
        // expose them. Deleted immediately after use.
        var scriptFile = Path.Combine(Path.GetTempPath(), $"enjiin-role-{Guid.NewGuid():N}.sql");
        await File.WriteAllTextAsync(scriptFile, statements, cancellationToken);

        try
        {
            var result = await _processRunner.RunAsync(
                psql,
                ["-h", "127.0.0.1", "-p", port.ToString(), "-U", AdminUser, "-d", "postgres", "-f", scriptFile],
                TimeSpan.FromSeconds(30),
                cancellationToken,
                new Dictionary<string, string> { ["PGPASSWORD"] = adminPassword });

            if (!result.Succeeded)
            {
                throw new ProvisioningException(
                    "Creating the application database user failed.",
                    CombineOutput(result));
            }
        }
        finally
        {
            try
            {
                File.Delete(scriptFile);
            }
            catch (IOException)
            {
                // Best effort; the file contains a random password only.
            }
        }
    }

    private static int GetFreePort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    private static string NewPassword()
    {
        // Alphanumeric only: the password travels through connection
        // strings and SQL literals, so quoting must stay trivial.
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var bytes = RandomNumberGenerator.GetBytes(32);
        var builder = new StringBuilder(32);
        foreach (var b in bytes)
        {
            builder.Append(alphabet[b % alphabet.Length]);
        }

        return builder.ToString();
    }

    private static string? CombineOutput(ProcessResult result)
    {
        var output = string.Join(
            Environment.NewLine,
            new[] { result.StandardOutput, result.StandardError }.Where(text => !string.IsNullOrWhiteSpace(text)));
        return output.Length == 0 ? null : output;
    }
}
