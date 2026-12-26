// A fake PostgreSQL tool set for the end-to-end update tests. The same
// program is published under several executable names and behaves
// exactly like the parts of PostgreSQL EnJiin invokes:
//
//   enjiin-stub-postgres --version   the discovery and version probe
//   postgres --version               the archive entry point
//   initdb -D <dir> ...              creates the marker files the provisioner checks
//   pg_ctl ... start|stop|--version  lifecycle (exit code is the signal)
//   psql -tAc <probe> | -f <script>  the role probe and the role script
//
// The end-to-end builds rename the manifest's detect executable to
// enjiin-stub-postgres so the PostgreSQL pre-installed on the CI
// runners is invisible to discovery and the catalog is exercised
// instead; only the stub answers to that name.
//
// It runs on the test runner only, never ships, and prints the version it
// was published with (assembly metadata) so each catalog version reports
// its own.

using System.Reflection;

var name = Path.GetFileNameWithoutExtension(Environment.ProcessPath) ?? "postgres";
var metadata = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
    .FirstOrDefault(attribute => attribute.Key == "StubPostgresVersion");
var version = metadata?.Value ?? "17.12.0";

return name.ToLowerInvariant() switch
{
    "postgres" or "enjiin-stub-postgres" => Postgres(version, args),
    "initdb" => InitDb(version, args),
    "pg_ctl" => PgCtl(version, args),
    "psql" => Psql(version, args),
    _ => 0,
};

static int Postgres(string version, string[] args)
{
    // The provisioner never launches the server binary itself; every
    // real invocation is a version probe.
    if (args.Contains("--version"))
    {
        Console.Out.WriteLine($"postgres (PostgreSQL) {version}");
    }

    return 0;
}

static int InitDb(string version, string[] args)
{
    if (args.Contains("--version"))
    {
        Console.Out.WriteLine($"initdb (PostgreSQL) {version}");
        return 0;
    }

    string? dataDirectory = null;
    for (var i = 0; i + 1 < args.Length; i++)
    {
        if (args[i] == "-D")
        {
            dataDirectory = args[i + 1];
        }
    }

    if (dataDirectory is null)
    {
        Console.Error.WriteLine("initdb: no data directory (-D) given");
        return 1;
    }

    // Real initdb creates the directory and its marker files; the
    // provisioner skips re-initialization when PG_VERSION exists.
    Directory.CreateDirectory(dataDirectory);
    File.WriteAllText(Path.Combine(dataDirectory, "PG_VERSION"), version.Split('.')[0] + Environment.NewLine);
    File.WriteAllText(Path.Combine(dataDirectory, "postgresql.conf"), "# stub" + Environment.NewLine);
    Console.Out.WriteLine($"Success. The managed cluster directory is {dataDirectory}.");
    return 0;
}

static int PgCtl(string version, string[] args)
{
    if (args.Contains("--version"))
    {
        Console.Out.WriteLine($"pg_ctl (PostgreSQL) {version}");
        return 0;
    }

    // The provisioner starts with -w (wait), so exit code 0 means the
    // server is ready, and stops with -m fast.
    if (args.Contains("start"))
    {
        Console.Out.WriteLine("waiting for server to start... done");
        Console.Out.WriteLine("server started");
        return 0;
    }

    if (args.Contains("stop"))
    {
        Console.Out.WriteLine("server stopped");
        return 0;
    }

    return 0;
}

static int Psql(string version, string[] args)
{
    if (args.Contains("--version"))
    {
        Console.Out.WriteLine($"psql (PostgreSQL) {version}");
        return 0;
    }

    // The role probe asks whether the app role exists; answering "1"
    // makes the provisioner skip role creation. The -f script creates
    // the role and the database; its exit code is what matters.
    if (args.Contains("-tAc"))
    {
        Console.Out.WriteLine("1");
        return 0;
    }

    if (args.Contains("-f"))
    {
        Console.Out.WriteLine("CREATE ROLE");
        Console.Out.WriteLine("CREATE DATABASE");
        return 0;
    }

    return 0;
}
