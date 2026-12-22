using GameStudio.Application;
using GameStudio.Components.Model;
using GameStudio.Components.Resolution;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Infrastructure.Database;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The managed provisioner against a scripted process runner: the exact
/// initdb, pg_ctl and psql calls, the password flow and the failure
/// paths. The real cluster lifecycle is exercised in the end-to-end
/// environment, not here.
/// </summary>
public class ManagedPostgresProvisionerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-provision-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeProcessRunner _runner = new();
    private readonly InMemorySecretStore _secrets = new();
    private readonly string _postgresPath;

    public ManagedPostgresProvisionerTests()
    {
        _postgresPath = Path.Combine(_root, "postgres-install");
        Directory.CreateDirectory(Path.Combine(_postgresPath, "bin"));
        foreach (var tool in new[] { "initdb", "pg_ctl", "psql" })
        {
            File.WriteAllText(Path.Combine(_postgresPath, "bin", tool + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)), "stub");
        }
    }

    /// <summary>
    /// The path of a stub PostgreSQL tool, with the OS-appropriate
    /// extension: the provisioner appends .exe on Windows, so the handler
    /// keys must match it exactly.
    /// </summary>
    private string ToolPath(string name) => Path.Combine(_postgresPath, "bin", name + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));

    private ResolvedComponent Postgres()
    {
        return new ResolvedComponent(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            GameStudio.Components.Resolution.ComponentOrigin.Managed,
            _postgresPath,
            "bin/postgres",
            "test component");
    }

    private ManagedPostgresProvisioner NewProvisioner()
    {
        return new ManagedPostgresProvisioner(_root, Postgres, _secrets, _runner);
    }

    [Fact]
    public async Task Provision_initializes_the_cluster_and_creates_the_role()
    {
        var scriptFileWithPassword = string.Empty;
        var initdbArguments = new List<IReadOnlyList<string>>();
        var pgCtlArguments = new List<IReadOnlyList<string>>();
        var psqlArguments = new List<IReadOnlyList<string>>();

        _runner.On(ToolPath("initdb"), args =>
        {
            initdbArguments.Add(args);
            // The real initdb creates the data directory itself.
            Directory.CreateDirectory(Path.Combine(_root, "database", "cluster"));
            File.WriteAllText(Path.Combine(_root, "database", "cluster", "PG_VERSION"), "17");
            return new ProcessResult(0, "initializing cluster", string.Empty, false);
        });
        _runner.On(ToolPath("pg_ctl"), args =>
        {
            pgCtlArguments.Add(args);
            return new ProcessResult(0, "server started", string.Empty, false);
        });
        _runner.On(ToolPath("psql"), args =>
        {
            psqlArguments.Add(args);
            // Role probe: first call says absent.
            if (args.Contains("-tAc"))
            {
                return new ProcessResult(0, " 0", string.Empty, false);
            }

            return new ProcessResult(0, "CREATE ROLE\nCREATE DATABASE", string.Empty, false);
        });

        var provisioned = await NewProvisioner().ProvisionAsync(CancellationToken.None);

        Assert.Contains("127.0.0.1", provisioned.ConnectionString);
        Assert.Contains($"Port={provisioned.Port}", provisioned.ConnectionString);
        Assert.Contains("Username=enjiin", provisioned.ConnectionString);
        Assert.Contains("Password=", provisioned.ConnectionString);

        // initdb: scram auth for local and host, password file passed.
        var initdbArgs = Assert.Single(initdbArguments);
        Assert.Contains("--auth-local=scram-sha-256", initdbArgs);
        Assert.Contains("--auth-host=scram-sha-256", initdbArgs);
        Assert.Contains("-U", initdbArgs);
        var pwFileIndex = initdbArgs.ToList().IndexOf("--pw-file");
        Assert.True(pwFileIndex >= 0, "initdb must receive --pw-file");
        var pwFile = initdbArgs[pwFileIndex + 1];
        Assert.False(File.Exists(pwFile), "the initdb password file must be deleted after use");

        // pg_ctl: loopback listen and a random port.
        var startArgs = Assert.Single(pgCtlArguments);
        Assert.Contains("listen_addresses=127.0.0.1", startArgs);
        Assert.Contains($"-p {provisioned.Port}", startArgs);
        Assert.Contains("-w", startArgs);

        // The passwords went to the secret store.
        Assert.NotNull(await _secrets.LoadAsync(ManagedPostgresProvisioner.AdminPasswordKey));
        Assert.NotNull(await _secrets.LoadAsync(ManagedPostgresProvisioner.AppPasswordKey));

        // Role creation ran from a file, not from the command line.
        var createArgs = psqlArguments.Single(args => args.Contains("-f"));
        var scriptPath = createArgs[createArgs.ToList().IndexOf("-f") + 1];
        Assert.False(File.Exists(scriptPath), "the role script must be deleted after use");
    }

    [Fact]
    public async Task Provision_reuses_an_initialized_cluster_without_initdb()
    {
        Directory.CreateDirectory(Path.Combine(_root, "database", "cluster"));
        File.WriteAllText(Path.Combine(_root, "database", "cluster", "PG_VERSION"), "17");

        var initdb = ToolPath("initdb");
        _runner.On(initdb, _ => new ProcessResult(0, string.Empty, string.Empty, false));
        _runner.On(ToolPath("pg_ctl"), _ => new ProcessResult(0, "server started", string.Empty, false));
        _runner.On(ToolPath("psql"), _ => new ProcessResult(0, " 1", string.Empty, false));

        await NewProvisioner().ProvisionAsync(CancellationToken.None);

        Assert.DoesNotContain(ToolPath("initdb"), _runner.Runs);
    }

    [Fact]
    public async Task Provision_fails_clearly_without_postgres_binaries()
    {
        var empty = Path.Combine(_root, "empty-postgres");
        Directory.CreateDirectory(empty);
        var provisioner = new ManagedPostgresProvisioner(
            _root,
            () => new ResolvedComponent(
                ComponentId.Parse("postgresql"),
                ComponentVersion.Parse("17.5.0"),
                GameStudio.Components.Resolution.ComponentOrigin.Managed,
                empty,
                "bin/postgres",
                "test component"),
            _secrets,
            _runner);

        var exception = await Assert.ThrowsAsync<ProvisioningException>(
            () => provisioner.ProvisionAsync(CancellationToken.None));

        Assert.Contains("bin", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Provision_fails_clearly_when_the_cluster_cannot_start()
    {
        Directory.CreateDirectory(Path.Combine(_root, "database", "cluster"));
        File.WriteAllText(Path.Combine(_root, "database", "cluster", "PG_VERSION"), "17");

        _runner.On(ToolPath("pg_ctl"), _ => new ProcessResult(1, string.Empty, "could not bind", false));
        _runner.On(ToolPath("psql"), _ => new ProcessResult(1, string.Empty, string.Empty, false));

        var exception = await Assert.ThrowsAsync<ProvisioningException>(
            () => NewProvisioner().ProvisionAsync(CancellationToken.None));

        Assert.Contains("failed to start", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(exception.Log);
    }

    [Fact]
    public async Task Stop_stops_the_cluster_when_this_provisioner_started_it()
    {
        Directory.CreateDirectory(Path.Combine(_root, "database", "cluster"));
        File.WriteAllText(Path.Combine(_root, "database", "cluster", "PG_VERSION"), "17");

        var pgCtl = ToolPath("pg_ctl");
        var stops = new List<IReadOnlyList<string>>();
        _runner.On(pgCtl, args =>
        {
            if (args.Contains("start"))
            {
                return new ProcessResult(0, "server started", string.Empty, false);
            }

            stops.Add(args);
            return new ProcessResult(0, "server stopped", string.Empty, false);
        });
        _runner.On(ToolPath("psql"), _ => new ProcessResult(0, " 1", string.Empty, false));

        var provisioner = NewProvisioner();
        await provisioner.ProvisionAsync(CancellationToken.None);
        await provisioner.StopAsync(CancellationToken.None);

        var stopArgs = Assert.Single(stops);
        Assert.Contains("stop", stopArgs);
        Assert.Contains("-m", stopArgs);
        Assert.Contains("fast", stopArgs);
    }

    [Fact]
    public async Task Stop_is_a_noop_when_nothing_was_started()
    {
        await NewProvisioner().StopAsync(CancellationToken.None);
        Assert.Empty(_runner.Runs);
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
