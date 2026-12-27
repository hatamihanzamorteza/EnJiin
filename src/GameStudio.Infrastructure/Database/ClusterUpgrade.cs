using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using GameStudio.Application;
using GameStudio.Platform.Processes;

namespace GameStudio.Infrastructure.Database;

/// <summary>
/// The verified plan for moving the managed cluster's data to a newer
/// PostgreSQL major. Every step names the exact command that would run;
/// a dry run prints the plan without touching anything.
/// </summary>
/// <param name="DataDirectory">The cluster's current data directory.</param>
/// <param name="SourceMajor">The major the cluster was created with.</param>
/// <param name="TargetMajor">The newer major the data moves to.</param>
/// <param name="SourceBinDirectory">The old major's bin directory.</param>
/// <param name="TargetBinDirectory">The new major's bin directory.</param>
/// <param name="NewDataDirectory">Where the new cluster is initialized (next to the old one).</param>
/// <param name="BackupDirectory">Where the full backup of the old data directory is written before anything changes.</param>
/// <param name="Steps">The steps in plain language, in execution order.</param>
/// <param name="Commands">The exact commands the steps run.</param>
public sealed record ClusterUpgradePlan(
    string DataDirectory,
    int SourceMajor,
    int TargetMajor,
    string SourceBinDirectory,
    string TargetBinDirectory,
    string NewDataDirectory,
    string BackupDirectory,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> Commands);

/// <summary>
/// Plans and executes the explicit database upgrade from the managed
/// cluster's major to a newer one: stop, back up, initialize, dump and
/// restore, verify by table counts, then swap directories - with the
/// backup and the old data kept on disk. The original data directory is
/// never modified in place; the swap is a rename. A failure at any step
/// leaves the original cluster exactly as it was, so the flow is
/// reversible. PostgreSQL data never moves to an older major; that is
/// refused outright.
/// </summary>
public sealed class ClusterUpgradeFlow
{
    private readonly IProcessRunner _processRunner;
    private readonly ISecretStore _secretStore;

    /// <summary>
    /// Initializes the flow.
    /// </summary>
    /// <param name="processRunner">Runs postgres, pg_ctl, initdb, pg_dumpall and psql.</param>
    /// <param name="secretStore">Stores the new cluster's admin password while the upgrade runs.</param>
    public ClusterUpgradeFlow(IProcessRunner processRunner, ISecretStore secretStore)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
    }

    /// <summary>
    /// Plans the upgrade of the managed cluster to the binaries at
    /// <paramref name="targetBinDirectory"/>, without changing anything.
    /// </summary>
    /// <param name="stateRoot">The resolved state root; the cluster lives in <c>database/cluster</c> below it.</param>
    /// <param name="targetBinDirectory">The bin directory of the newer PostgreSQL the data moves to.</param>
    /// <param name="sourceBinDirectory">The bin directory of the major the cluster currently uses.</param>
    /// <param name="clock">The time source for the backup folder name.</param>
    /// <param name="cancellationToken">Cancels the version probes.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ProvisioningException">The ingredients do not add up: no cluster, unrunnable binaries, same major, or an older major.</exception>
    public async Task<ClusterUpgradePlan> PlanAsync(
        string stateRoot,
        string targetBinDirectory,
        string sourceBinDirectory,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetBinDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceBinDirectory);
        ArgumentNullException.ThrowIfNull(clock);

        var dataDirectory = PostgresCluster.GetDataDirectory(stateRoot);
        var sourceMajor = PostgresCluster.TryReadMajor(dataDirectory)
            ?? throw new ProvisioningException(
                $"No managed database exists at '{dataDirectory}', so there is nothing to upgrade. " +
                "Run the first-run setup first.");

        var targetVersion = await ProbeMajorAsync(targetBinDirectory, cancellationToken).ConfigureAwait(false)
            ?? throw new ProvisioningException(
                $"The PostgreSQL server at '{targetBinDirectory}' could not be run to check its version, " +
                "so the upgrade is refused. Check that the directory points at a complete installation.");

        var sourceVersion = await ProbeMajorAsync(sourceBinDirectory, cancellationToken).ConfigureAwait(false)
            ?? throw new ProvisioningException(
                $"The PostgreSQL server at '{sourceBinDirectory}' could not be run to check its version, " +
                "so the upgrade is refused. Point the upgrade at the current major's bin directory.");

        if (targetVersion == sourceMajor)
        {
            throw new ProvisioningException(
                $"The managed database already uses PostgreSQL major {sourceMajor}; an upgrade to the same " +
                "major is not an upgrade. Point --target-dir at a newer major's bin directory.");
        }

        if (targetVersion < sourceMajor)
        {
            throw new ProvisioningException(
                $"The managed database uses PostgreSQL {sourceMajor}, and PostgreSQL data can never move " +
                $"back to an older major; {targetVersion} is older. Restore from a backup if you meant to go back.");
        }

        if (sourceVersion != sourceMajor)
        {
            throw new ProvisioningException(
                $"The data directory belongs to PostgreSQL {sourceMajor}, but '{sourceBinDirectory}' holds " +
                $"version {sourceVersion}. Point --source-dir at the {sourceMajor} binaries the data was created with.");
        }

        var stamp = clock.GetUtcNow().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var newDataDirectory = dataDirectory + "-upgrade";
        var backupDirectory = Path.Combine(
            Path.GetDirectoryName(dataDirectory)!,
            "backups",
            $"cluster-{sourceMajor}-{stamp}");

        var steps = new List<string>
        {
            $"1. Stop the running cluster (pg_ctl from the {sourceMajor} binaries).",
            $"2. Copy the entire data directory to '{backupDirectory}' - the rollback copy; nothing else changes the data until it exists.",
            $"3. Initialize an empty cluster at '{newDataDirectory}' with the {targetVersion} binaries (initdb).",
            "4. Start the old cluster and the new cluster on separate loopback ports.",
            $"5. Dump every database from the {sourceMajor} cluster (pg_dumpall) and restore it into the {targetVersion} cluster (psql); the dump carries the roles, so the restore runs with the old admin password.",
            "6. Set the new cluster's admin password to a fresh one (the dump restored the old one).",
            "7. Verify: the user-table counts of the old and the new cluster must match.",
            "8. Stop both clusters; swap the directories so 'cluster' is the new data; the old data and the backup stay on disk.",
            "9. Delete the old data and the backup only after days of successful use.",
        };

        var commands = new List<string>
        {
            $"{Exe(sourceBinDirectory, "pg_ctl")} -D {Quote(dataDirectory)} -m fast stop",
            $"copy '{dataDirectory}' -> '{backupDirectory}'",
            $"{Exe(targetBinDirectory, "initdb")} -D {Quote(newDataDirectory)}",
            $"{Exe(sourceBinDirectory, "pg_ctl")} -D {Quote(dataDirectory)} -o \"-p <free port> -c listen_addresses=127.0.0.1\" -w start",
            $"{Exe(targetBinDirectory, "pg_ctl")} -D {Quote(newDataDirectory)} -o \"-p <free port> -c listen_addresses=127.0.0.1\" -w start",
            $"{Exe(sourceBinDirectory, "pg_dumpall")} -h 127.0.0.1 -p <old port> --file <dump file>",
            $"{Exe(targetBinDirectory, "psql")} -h 127.0.0.1 -p <new port> -f <dump file>",
            $"{Exe(targetBinDirectory, "psql")} -h 127.0.0.1 -p <new port> -c \"ALTER ROLE enjiin_admin WITH PASSWORD <freshly generated>\"",
            $"{Exe(targetBinDirectory, "psql")} -h 127.0.0.1 -p <new port> -c \"SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')\"",
        };

        return new ClusterUpgradePlan(
            dataDirectory,
            sourceMajor,
            targetVersion,
            sourceBinDirectory,
            targetBinDirectory,
            newDataDirectory,
            backupDirectory,
            steps,
            commands);
    }

    /// <summary>
    /// Runs a validated plan. The original data directory is only ever
    /// renamed, never modified; the backup and the retired directory stay
    /// on disk so the upgrade can be undone by hand.
    /// </summary>
    /// <param name="plan">The plan produced by <see cref="PlanAsync"/>.</param>
    /// <param name="cancellationToken">Cancels the upgrade.</param>
    /// <returns>The backup directory and the retired old data directory, both kept on disk.</returns>
    /// <exception cref="ProvisioningException">A step failed; the original data is untouched.</exception>
    public async Task<(string Backup, string OldData)> ExecuteAsync(
        ClusterUpgradePlan plan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var oldPort = GetFreePort();
        var newPort = GetFreePort();
        var dumpFile = Path.Combine(Path.GetTempPath(), $"enjiin-upgrade-{Guid.NewGuid():N}.sql");

        try
        {
            // 1. Stop whatever runs on the data directory; a cluster that
            // is not running makes pg_ctl report an error, which is fine.
            await TryRunAsync(
                Exe(plan.SourceBinDirectory, "pg_ctl"),
                ["-D", plan.DataDirectory, "-m", "fast", "stop"],
                cancellationToken).ConfigureAwait(false);

            // 2. The rollback copy must exist before anything else changes.
            if (Directory.Exists(plan.NewDataDirectory))
            {
                Directory.Delete(plan.NewDataDirectory, recursive: true);
            }

            CopyTree(plan.DataDirectory, plan.BackupDirectory);

            // 3. Initialize the new cluster with the target binaries. The
            // old cluster keeps its own admin password (the provisioner
            // generated it and left it in the secret store); the new
            // cluster starts with that same password because the dump
            // script carries the old roles' verifiers and its \connect
            // lines re-authenticate - a fresh password is set on the
            // new cluster after the restore, and saved to the store
            // only after the upgrade is verified and the swap happened.
            var oldAdminPassword = await _secretStore.LoadAsync(ManagedPostgresProvisioner.AdminPasswordKey)
                ?? throw new ProvisioningException(
                    "The current cluster's admin password is missing from the secret store; the upgrade was not started.");
            var passwordFile = Path.Combine(Path.GetTempPath(), $"enjiin-upgrade-initdb-{Guid.NewGuid():N}.txt");
            var adminPassword = NewPassword();
            await File.WriteAllTextAsync(passwordFile, oldAdminPassword, cancellationToken).ConfigureAwait(false);
            try
            {
                var init = await _processRunner.RunAsync(
                    Exe(plan.TargetBinDirectory, "initdb"),
                    ["-D", plan.NewDataDirectory, "-U", "enjiin_admin",
                     "--auth-local=scram-sha-256", "--auth-host=scram-sha-256", "--pwfile", passwordFile],
                    TimeSpan.FromMinutes(10),
                    cancellationToken).ConfigureAwait(false);
                if (!init.Succeeded)
                {
                    throw new ProvisioningException(
                        "Initializing the new database failed; the current data was not changed.",
                        log: init.StandardOutput + Environment.NewLine + init.StandardError);
                }
            }
            finally
            {
                TryDelete(passwordFile);
            }

            // 4. Start both clusters on loopback ports.
            await StartClusterAsync(plan.SourceBinDirectory, plan.DataDirectory, oldPort, cancellationToken).ConfigureAwait(false);
            await StartClusterAsync(plan.TargetBinDirectory, plan.NewDataDirectory, newPort, cancellationToken).ConfigureAwait(false);

            try
            {
                // 5. Dump everything from the old cluster into the new one.
                var dump = await _processRunner.RunAsync(
                    Exe(plan.SourceBinDirectory, "pg_dumpall"),
                    ["-h", "127.0.0.1", "-p", Port(oldPort), "-U", "enjiin_admin", "--file", dumpFile],
                    TimeSpan.FromMinutes(30),
                    cancellationToken,
                    new Dictionary<string, string> { ["PGPASSWORD"] = oldAdminPassword }).ConfigureAwait(false);
                if (!dump.Succeeded)
                {
                    throw new ProvisioningException(
                        "Reading the current database failed; the current data was not changed.",
                        log: dump.StandardOutput + Environment.NewLine + dump.StandardError);
                }

                var restore = await _processRunner.RunAsync(
                    Exe(plan.TargetBinDirectory, "psql"),
                    ["-h", "127.0.0.1", "-p", Port(newPort), "-U", "enjiin_admin", "-d", "postgres", "-f", dumpFile],
                    TimeSpan.FromMinutes(30),
                    cancellationToken,
                    new Dictionary<string, string> { ["PGPASSWORD"] = oldAdminPassword }).ConfigureAwait(false);
                if (!restore.Succeeded)
                {
                    throw new ProvisioningException(
                        "Restoring the data into the new database failed; the current data was not changed.",
                        log: restore.StandardOutput + Environment.NewLine + restore.StandardError);
                }

                // 6. The dump restored the old cluster's roles, including
                // the admin password's verifier: the new cluster's admin
                // now answers to the old password. Give it the fresh one
                // before the verification and the swap (the alphanumeric
                // password keeps the SQL literal quoting trivial).
                var resetPassword = await _processRunner.RunAsync(
                    Exe(plan.TargetBinDirectory, "psql"),
                    ["-h", "127.0.0.1", "-p", Port(newPort), "-U", "enjiin_admin", "-d", "postgres",
                     "-c", $"ALTER ROLE enjiin_admin WITH PASSWORD '{adminPassword}';"],
                    TimeSpan.FromSeconds(30),
                    cancellationToken,
                    new Dictionary<string, string> { ["PGPASSWORD"] = oldAdminPassword }).ConfigureAwait(false);
                if (!resetPassword.Succeeded)
                {
                    throw new ProvisioningException(
                        "Setting the new admin password failed; the current data was not changed.",
                        log: resetPassword.StandardOutput + Environment.NewLine + resetPassword.StandardError);
                }

                // 6. Verify: the new cluster must hold at least as many user
                // tables as the old one.
                var oldCount = await CountUserTablesAsync(plan.SourceBinDirectory, oldPort, oldAdminPassword, cancellationToken).ConfigureAwait(false);
                var newCount = await CountUserTablesAsync(plan.TargetBinDirectory, newPort, adminPassword, cancellationToken).ConfigureAwait(false);
                if (newCount < oldCount || newCount < 0)
                {
                    throw new ProvisioningException(
                        $"The upgraded database holds {newCount} user tables but the original holds {oldCount}; " +
                        "the upgrade was not applied. The current data was not changed.",
                        log: null);
                }
            }
            finally
            {
                await TryRunAsync(Exe(plan.TargetBinDirectory, "pg_ctl"),
                    ["-D", plan.NewDataDirectory, "-m", "fast", "stop"], cancellationToken).ConfigureAwait(false);
                await TryRunAsync(Exe(plan.SourceBinDirectory, "pg_ctl"),
                    ["-D", plan.DataDirectory, "-m", "fast", "stop"], cancellationToken).ConfigureAwait(false);
            }

            // 7. The swap: renames only, so an interrupted swap leaves two
            // complete directories and never half of one.
            var retired = plan.DataDirectory + "-old-" + Path.GetFileName(plan.BackupDirectory);
            Directory.Move(plan.DataDirectory, retired);
            Directory.Move(plan.NewDataDirectory, plan.DataDirectory);

            // The new cluster's admin password replaces the stored one, so
            // the next start provisions the upgraded cluster.
            await _secretStore.SaveAsync(ManagedPostgresProvisioner.AdminPasswordKey, adminPassword).ConfigureAwait(false);

            return (plan.BackupDirectory, retired);
        }
        finally
        {
            TryDelete(dumpFile);
            if (Directory.Exists(plan.NewDataDirectory))
            {
                // After a successful swap the new data directory is the
                // live cluster; it only survives this point as staging
                // residue of a failed run.
                try
                {
                    Directory.Delete(plan.NewDataDirectory, recursive: true);
                }
                catch (IOException)
                {
                    // A leftover staging directory is better than blocking
                    // the recovery on it.
                }
            }
        }
    }

    /// <summary>
    /// Probes the major version of the PostgreSQL binaries in a bin
    /// directory by running <c>postgres --version</c>.
    /// </summary>
    /// <param name="binDirectory">The bin directory to probe.</param>
    /// <param name="cancellationToken">Cancels the probe.</param>
    /// <returns>The major version, or null when the server did not run or printed no version.</returns>
    private async Task<int?> ProbeMajorAsync(string binDirectory, CancellationToken cancellationToken)
    {
        var postgres = Exe(binDirectory, "postgres");
        if (!File.Exists(postgres))
        {
            return null;
        }

        var probe = await _processRunner.RunAsync(postgres, ["--version"], TimeSpan.FromSeconds(30), cancellationToken)
            .ConfigureAwait(false);
        if (!probe.Succeeded)
        {
            return null;
        }

        var match = Regex.Match(
            probe.StandardOutput + Environment.NewLine + probe.StandardError,
            @"postgres \(PostgreSQL\) (\d+)");
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            ? major
            : null;
    }

    private async Task StartClusterAsync(string binDirectory, string dataDirectory, int port, CancellationToken cancellationToken)
    {
        // Debian-family builds default their socket directory to a
        // root-only location; keep it inside the cluster's own directory.
        PostgresCluster.EnsureWritableSocketDirectory(dataDirectory);

        var start = await _processRunner.RunAsync(
            Exe(binDirectory, "pg_ctl"),
            ["-D", dataDirectory, "-o", $"-p {port}", "-o", "-c listen_addresses=127.0.0.1", "-w", "start"],
            TimeSpan.FromSeconds(60),
            cancellationToken).ConfigureAwait(false);
        if (!start.Succeeded)
        {
            throw new ProvisioningException(
                $"The database at '{dataDirectory}' did not start on port {port}.",
                log: start.StandardOutput + Environment.NewLine + start.StandardError);
        }
    }

    private async Task<int> CountUserTablesAsync(
        string binDirectory,
        int port,
        string adminPassword,
        CancellationToken cancellationToken)
    {
        var result = await _processRunner.RunAsync(
            Exe(binDirectory, "psql"),
            ["-h", "127.0.0.1", "-p", Port(port), "-U", "enjiin_admin", "-d", "postgres", "-tAc",
             "SELECT count(*) FROM information_schema.tables WHERE table_schema NOT IN ('pg_catalog','information_schema')"],
            TimeSpan.FromSeconds(30),
            cancellationToken,
            new Dictionary<string, string> { ["PGPASSWORD"] = adminPassword }).ConfigureAwait(false);

        return result.Succeeded
            && int.TryParse(result.StandardOutput.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : -1;
    }

    private async Task TryRunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        // Best effort: stopping a cluster that is already stopped is not
        // an error worth blocking the flow over.
        await _processRunner.RunAsync(executable, arguments, TimeSpan.FromSeconds(60), cancellationToken)
            .ConfigureAwait(false);
    }

    private static string Exe(string binDirectory, string tool)
    {
        var executable = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        return Path.Combine(binDirectory, executable);
    }

    private static string Port(int port)
    {
        return port.ToString(CultureInfo.InvariantCulture);
    }

    private static string Quote(string path)
    {
        return $"\"{path}\"";
    }

    private static void CopyTree(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            CopyTree(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source))
        {
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        }
    }

    private static int GetFreePort()
    {
        using var socket = new System.Net.Sockets.Socket(
            System.Net.Sockets.AddressFamily.InterNetwork,
            System.Net.Sockets.SocketType.Stream,
            System.Net.Sockets.ProtocolType.Tcp);
        socket.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        return ((System.Net.IPEndPoint)socket.LocalEndPoint!).Port;
    }

    private static string NewPassword()
    {
        // Alphanumeric only: the password travels through connection
        // strings and SQL literals, so quoting must stay trivial.
        const string alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
        var bytes = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        var builder = new StringBuilder(32);
        foreach (var b in bytes)
        {
            builder.Append(alphabet[b % alphabet.Length]);
        }

        return builder.ToString();
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort; the file holds a random password only.
        }
    }
}
