using GameStudio.Components.Tests.Fakes;
using GameStudio.Infrastructure.Database;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The explicit database upgrade flow: the plan validates the
/// ingredients (an existing cluster, both majors' runnable binaries, a
/// newer target, a matching source) and the execution copies, dumps,
/// restores, verifies and swaps - leaving the original untouched when
/// anything fails. The real 16-to-17 upgrade runs in the
/// real-postgres workflow; these tests prove the rules and the order
/// against a scripted process runner.
/// </summary>
public sealed class ClusterUpgradeFlowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-upgrade-tests", Guid.NewGuid().ToString("N"));
    private readonly InMemorySecretStore _secrets = new();
    private readonly FakeProcessRunner _runner = new();

    private string Ext(string name) => name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);

    /// <summary>A PostgreSQL bin directory answering the given version.</summary>
    private string CreateBinaries(string version)
    {
        var bin = Path.Combine(_root, "bins", version.Replace('.', '_'));
        Directory.CreateDirectory(bin);
        foreach (var tool in new[] { "postgres", "initdb", "pg_ctl", "pg_dumpall", "psql" })
        {
            File.WriteAllText(Path.Combine(bin, Ext(tool)), "stub");
        }

        var major = version.Split('.')[0];
        _runner.On(Path.Combine(bin, Ext("postgres")), args => args.Contains("--version")
            ? new ProcessResult(0, $"postgres (PostgreSQL) {version}", string.Empty, false)
            : new ProcessResult(0, string.Empty, string.Empty, false));
        _runner.On(Path.Combine(bin, Ext("initdb")), args =>
        {
            // The real initdb creates the data directory it was pointed at.
            var index = args.ToList().IndexOf("-D");
            if (index >= 0 && index + 1 < args.Count)
            {
                Directory.CreateDirectory(args[index + 1]);
                File.WriteAllText(Path.Combine(args[index + 1], "PG_VERSION"), major);
            }

            return new ProcessResult(0, "ok", string.Empty, false);
        });
        _runner.On(Path.Combine(bin, Ext("pg_ctl")), args => new ProcessResult(0, "ok", string.Empty, false));
        _runner.On(Path.Combine(bin, Ext("psql")), args => args.Contains("-tAc")
            ? new ProcessResult(0, " 3", string.Empty, false)
            : new ProcessResult(0, "ok", string.Empty, false));
        _runner.On(Path.Combine(bin, Ext("pg_dumpall")), _ => new ProcessResult(0, "dumped", string.Empty, false));
        return bin;
    }

    private string CreateCluster(int major)
    {
        var dataDirectory = PostgresCluster.GetDataDirectory(_root);
        Directory.CreateDirectory(dataDirectory);
        File.WriteAllText(Path.Combine(dataDirectory, PostgresCluster.VersionFileName), major.ToString());
        File.WriteAllText(Path.Combine(dataDirectory, "postgresql.conf"), "# the cluster\n");

        // A cluster this data directory represents was provisioned by
        // the provisioner, which always stores its admin password -
        // the upgrade reads the old cluster with exactly that password.
        _secrets.SaveAsync(ManagedPostgresProvisioner.AdminPasswordKey, "the-old-admin-password")
            .GetAwaiter().GetResult();
        return dataDirectory;
    }

    private ClusterUpgradeFlow NewFlow() => new(_runner, _secrets);

    [Fact]
    public async Task The_plan_validates_the_ingredients_and_names_every_step()
    {
        var dataDirectory = CreateCluster(17);
        var sourceBin = CreateBinaries("17.12.0");
        var targetBin = CreateBinaries("18.7.0");

        var plan = await NewFlow().PlanAsync(
            _root, targetBin, sourceBin, new FixedClock(), CancellationToken.None);

        Assert.Equal(dataDirectory, plan.DataDirectory);
        Assert.Equal(17, plan.SourceMajor);
        Assert.Equal(18, plan.TargetMajor);
        Assert.Equal(dataDirectory + "-upgrade", plan.NewDataDirectory);
        Assert.Contains(plan.Steps, step => step.Contains("Copy the entire data directory", StringComparison.Ordinal));
        Assert.Contains(plan.Steps, step => step.Contains("Verify", StringComparison.Ordinal));
        Assert.Contains(plan.Commands, command => command.Contains("pg_dumpall", StringComparison.Ordinal));
        Assert.True(Directory.Exists(dataDirectory), "planning changes nothing");
        Assert.False(Directory.Exists(plan.NewDataDirectory), "planning changes nothing");
    }

    [Fact]
    public async Task Without_a_cluster_the_plan_is_refused()
    {
        var exception = await Assert.ThrowsAsync<GameStudio.Application.ProvisioningException>(
            () => NewFlow().PlanAsync(
                _root,
                CreateBinaries("18.7.0"),
                CreateBinaries("17.12.0"),
                new FixedClock(),
                CancellationToken.None));

        Assert.Contains("nothing to upgrade", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_same_major_is_refused_as_not_an_upgrade()
    {
        CreateCluster(17);
        var bin = CreateBinaries("17.12.0");

        var exception = await Assert.ThrowsAsync<GameStudio.Application.ProvisioningException>(
            () => NewFlow().PlanAsync(_root, bin, bin, new FixedClock(), CancellationToken.None));

        Assert.Contains("same major is not an upgrade", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_older_major_is_refused_outright()
    {
        CreateCluster(17);
        var sourceBin = CreateBinaries("17.12.0");
        var targetBin = CreateBinaries("16.4.0");

        var exception = await Assert.ThrowsAsync<GameStudio.Application.ProvisioningException>(
            () => NewFlow().PlanAsync(_root, targetBin, sourceBin, new FixedClock(), CancellationToken.None));

        Assert.Contains("never move back to an older major", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_source_directory_of_the_wrong_major_is_refused()
    {
        CreateCluster(17);
        var sourceBin = CreateBinaries("16.4.0");
        var targetBin = CreateBinaries("18.7.0");

        var exception = await Assert.ThrowsAsync<GameStudio.Application.ProvisioningException>(
            () => NewFlow().PlanAsync(_root, targetBin, sourceBin, new FixedClock(), CancellationToken.None));

        Assert.Contains("binaries the data was created with", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_admin_password_refuses_to_start_the_upgrade()
    {
        CreateCluster(17);
        var sourceBin = CreateBinaries("17.12.0");
        var targetBin = CreateBinaries("18.7.0");

        // A secret store without the cluster's admin password (a store
        // the provisioner never wrote to) means the old cluster cannot
        // be read: the upgrade must refuse before anything changes.
        var flow = new ClusterUpgradeFlow(_runner, new InMemorySecretStore());
        var plan = await flow.PlanAsync(_root, targetBin, sourceBin, new FixedClock(), CancellationToken.None);

        var exception = await Assert.ThrowsAsync<GameStudio.Application.ProvisioningException>(
            () => flow.ExecuteAsync(plan, CancellationToken.None));

        Assert.Contains("admin password is missing", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_execution_backs_up_swaps_and_keeps_the_original()
    {
        var dataDirectory = CreateCluster(17);
        File.WriteAllText(Path.Combine(dataDirectory, "marker.txt"), "the user's data");
        var sourceBin = CreateBinaries("17.12.0");
        var targetBin = CreateBinaries("18.7.0");

        var flow = NewFlow();
        var plan = await flow.PlanAsync(_root, targetBin, sourceBin, new FixedClock(), CancellationToken.None);
        var (backup, oldData) = await flow.ExecuteAsync(plan, CancellationToken.None);

        // The backup holds a full copy of the original data.
        Assert.True(Directory.Exists(backup));
        Assert.True(File.Exists(Path.Combine(backup, "marker.txt")));

        // The live cluster directory now belongs to the new major.
        Assert.Equal("18", File.ReadAllText(Path.Combine(dataDirectory, PostgresCluster.VersionFileName)).Trim());

        // The retired original stays on disk for manual recovery.
        Assert.True(Directory.Exists(oldData));
        Assert.True(File.Exists(Path.Combine(oldData, "marker.txt")));

        // The new admin password reached the secret store so the next
        // start can provision the upgraded cluster.
        Assert.NotNull(await _secrets.LoadAsync(ManagedPostgresProvisioner.AdminPasswordKey));
    }

    [Fact]
    public async Task A_failed_verification_leaves_the_original_untouched()
    {
        var dataDirectory = CreateCluster(17);
        var sourceBin = CreateBinaries("17.12.0");
        var targetBin = CreateBinaries("18.7.0");

        // The new cluster will report fewer tables than the old one.
        _runner.On(Path.Combine(targetBin, Ext("psql")), args => args.Contains("-tAc")
            ? new ProcessResult(0, " 1", string.Empty, false)
            : new ProcessResult(0, "ok", string.Empty, false));

        var flow = NewFlow();
        var plan = await flow.PlanAsync(_root, targetBin, sourceBin, new FixedClock(), CancellationToken.None);

        var exception = await Assert.ThrowsAsync<GameStudio.Application.ProvisioningException>(
            () => flow.ExecuteAsync(plan, CancellationToken.None));

        Assert.Contains("user tables", exception.Message, StringComparison.Ordinal);
        Assert.Equal("17", File.ReadAllText(Path.Combine(dataDirectory, PostgresCluster.VersionFileName)).Trim());
        Assert.False(Directory.Exists(plan.NewDataDirectory), "the staging cluster is cleaned up");
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 12, 27, 12, 0, 0, TimeSpan.Zero);
        }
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
