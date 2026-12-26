// A fake PostgreSQL tool set for the end-to-end update tests. The same
// program is published under several executable names and behaves
// exactly like the parts of PostgreSQL EnJiin invokes:
//
//   enjiin-stub-postgres --version   the discovery and version probe
//   postgres --version               the archive entry point
//   postgres --serve --port N --data <dir>
//                                   the tiny wire-protocol server
//   initdb -D <dir> ...              creates the marker files the provisioner checks
//   pg_ctl ... start|stop|--version  lifecycle (spawn, readiness, stop)
//   psql -tAc <probe> | -f <script>  the role probe and the role script
//
// The server implements just enough of PostgreSQL's client/server
// protocol (v3) for the product's real Npgsql stack to connect, probe
// liveness, read an empty migration history and "apply" migrations:
// every handshake step is answered, SELECT 1 yields a row, every other
// statement completes successfully. The app's managed-database path
// therefore runs end to end - pg_ctl start, connection, migrations -
// against a server that never executes SQL. It exists only so the
// first-run scenario can be proven on machines without PostgreSQL.
//
// The end-to-end builds rename the manifest's detect executable to
// enjiin-stub-postgres so the PostgreSQL pre-installed on the CI
// runners is invisible to discovery and the catalog is exercised
// instead; only the stub answers to that name.
//
// It runs on the test runner only, never ships, and prints the version it
// was published with (assembly metadata) so each catalog version reports
// its own.

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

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
    // direct invocation is a version probe.
    if (args.Contains("--version"))
    {
        Console.Out.WriteLine($"postgres (PostgreSQL) {version}");
        return 0;
    }

    if (args.Contains("--serve"))
    {
        return Serve(version, args);
    }

    return 0;
}

static int Serve(string version, string[] args)
{
    int port = 0;
    string? dataDirectory = null;
    for (var i = 0; i + 1 < args.Length; i++)
    {
        if (args[i] == "--port")
        {
            int.TryParse(args[i + 1], out port);
        }
        else if (args[i] == "--data")
        {
            dataDirectory = args[i + 1];
        }
    }

    if (port <= 0)
    {
        Console.Error.WriteLine("stub-postgres: --serve needs --port");
        return 1;
    }

    // Real PostgreSQL records its PID in postmaster.pid inside the data
    // directory; pg_ctl stop reads it to find the server process.
    if (!string.IsNullOrEmpty(dataDirectory))
    {
        Directory.CreateDirectory(dataDirectory);
        File.WriteAllText(Path.Combine(dataDirectory, "postmaster.pid"),
            Environment.ProcessId + Environment.NewLine);
    }

    var listener = new TcpListener(IPAddress.Loopback, port);
    listener.Start();
    Console.Out.WriteLine($"stub-postgres: listening on 127.0.0.1:{port} as {version}");

    var clients = new List<Task>();
    while (true)
    {
        Task clientTask;
        try
        {
            var client = listener.AcceptTcpClient();
            clientTask = Task.Run(() => ServeClient(client));
        }
        catch (SocketException)
        {
            // The listener was torn down by process exit.
            return 0;
        }

        clients.Add(clientTask);
        clients.RemoveAll(task => task.IsCompleted);
    }
}

static void ServeClient(TcpClient client)
{
    using var _ = client;
    using var stream = client.GetStream();

    var statements = new Dictionary<string, string>(StringComparer.Ordinal);
    var portals = new Dictionary<string, string>(StringComparer.Ordinal);
    var transaction = new StubTransactionTracker();

    using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
    using var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);

    // The first message is the startup or SSL request; it carries no
    // type byte.
    var first = ReadStartupBody(reader);
    if (first is null)
    {
        return;
    }

    if (first.Value.Kind == StartupKind.Secure)
    {
        WriteByte(writer, (byte)'N'); // no TLS, plain text follows
        var second = ReadStartupBody(reader);
        if (second is null || second.Value.Kind != StartupKind.Normal)
        {
            return;
        }
    }
    else if (first.Value.Kind == StartupKind.Cancel)
    {
        return;
    }

    AuthenticationOk(writer);
    ParameterStatus(writer, "server_version", "17.12");
    ParameterStatus(writer, "client_encoding", "UTF8");
    ParameterStatus(writer, "standard_conforming_strings", "on");
    BackendKeyData(writer, Environment.ProcessId, Random.Shared.Next());
    ReadyForQuery(writer, new StubTransactionTracker());

    while (true)
    {
        int type;
        try
        {
            type = reader.ReadByte();
        }
        catch (EndOfStreamException)
        {
            return;
        }

        var length = ReadInt32BigEndian(reader);
        var payload = reader.ReadBytes(length - 4);

        switch ((char)type)
        {
            case 'Q':
                var sql = ReadNullTerminated(payload);
                Log("Q: " + sql.Replace("\n", " ")[..Math.Min(160, sql.Length)]);
                AnswerSimple(writer, sql, transaction);
                ReadyForQuery(writer, transaction);
                break;

            case 'P':
                ParseStatement(payload, statements);
                WriteByte(writer, (byte)'1'); // ParseComplete
                WriteInt32BigEndian(writer, 4);
                writer.Flush();
                break;

            case 'B':
                BindPortal(payload, portals, statements);
                WriteByte(writer, (byte)'2'); // BindComplete
                WriteInt32BigEndian(writer, 4);
                writer.Flush();
                break;

            case 'D':
                Describe(payload, portals, statements, writer);
                writer.Flush();
                break;

            case 'E':
                AnswerExecute(writer, payload, portals, transaction);
                break;

            case 'S':
                ReadyForQuery(writer, transaction);
                break;

            case 'H':
                writer.Flush();
                break;

            case 'X':
                return;

            default:
                // Anything unmodelled answers with a soft error and a
                // ready marker, so the client never hangs.
                ErrorResponse(writer, $"stub-postgres does not implement message '{(char)type}'");
                ReadyForQuery(writer, transaction);
                break;
        }
    }
}

static void AnswerSimple(BinaryWriter writer, string sql, StubTransactionTracker transaction)
{
    // Npgsql's connection bootstrap sends one simple query carrying
    // four statements (version, types, composite fields, enum fields);
    // real PostgreSQL answers one result set per statement, in order.
    if (sql.Contains("SELECT ns.nspname, t.oid", StringComparison.OrdinalIgnoreCase))
    {
        AnswerBootstrapBatch(writer, transaction);
        return;
    }

    // Every other simple query observed from the product carries one
    // statement; leading line comments are stripped before it is
    // classified.
    var statement = StripLineComments(sql);
    if (statement.Length == 0)
    {
        CommandComplete(writer, "SELECT 0", transaction);
        return;
    }

    AnswerOneSimple(writer, statement, transaction);
}

static void AnswerBootstrapBatch(BinaryWriter writer, StubTransactionTracker transaction)
{
    // 1. SELECT version()
    RowDescription(writer, ("version", 25, (short)-1));
    DataRow(writer, "PostgreSQL 17.12 (stub), 64-bit");
    CommandComplete(writer, "SELECT 1", transaction);

    // 2. The backend types query: one row is enough (see
    //    AnswerBackendTypes).
    AnswerBackendTypes(writer, transaction);

    // 3. Composite type fields: no composites exist.
    RowDescription(
        writer,
        ("oid", 26, 4),
        ("attname", 19, 64),
        ("atttypid", 26, 4));
    CommandComplete(writer, "SELECT 0", transaction);

    // 4. Enum fields: no enums exist.
    RowDescription(
        writer,
        ("oid", 26, 4),
        ("enumlabel", 19, 64));
    CommandComplete(writer, "SELECT 0", transaction);
}

static string StripLineComments(string sql)
{
    var lines = sql.Split('\n');
    var first = 0;
    while (first < lines.Length && lines[first].TrimStart().StartsWith("--", StringComparison.Ordinal))
    {
        first++;
    }

    return string.Join('\n', lines[first..]).Trim();
}

static void AnswerOneSimple(BinaryWriter writer, string sql, StubTransactionTracker transaction)
{
    if (sql.StartsWith("SELECT version()", StringComparison.OrdinalIgnoreCase))
    {
        RowDescription(writer, ("version", 25, (short)-1));
        DataRow(writer, "PostgreSQL 17.12 (stub), 64-bit");
        CommandComplete(writer, "SELECT 1", transaction);
        return;
    }

    if (IsSelectOne(sql))
    {
        SimpleRowDescription(writer, integer: true);
        DataRow(writer, "1");
        CommandComplete(writer, "SELECT 1", transaction);
        return;
    }

    if (IsBackendTypesQuery(sql))
    {
        AnswerBackendTypes(writer, transaction);
        return;
    }

    if (sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
    {
        // A SELECT with no rows describes the shape and completes;
        // readers see an empty result (for the migration history that
        // means "nothing applied yet").
        SimpleRowDescription(writer, integer: false);
        CommandComplete(writer, "SELECT 0", transaction);
        return;
    }

    CommandComplete(writer, CommandTag(sql), transaction);
}

static void AnswerExecute(BinaryWriter writer, byte[] payload, Dictionary<string, string> portals, StubTransactionTracker transaction)
{
    // In the extended protocol the Describe message already delivered
    // the row description; Execute only adds rows and completion.
    var portal = ReadNullTerminated(payload);
    var sql = portals.GetValueOrDefault(portal, string.Empty);

    if (IsSelectOne(sql))
    {
        DataRow(writer, "1");
        CommandComplete(writer, "SELECT 1", transaction);
    }
    else if (IsBackendTypesQuery(sql))
    {
        DataRow(writer, "pg_catalog", "25", "text", "b", "f", null);
        CommandComplete(writer, "SELECT 1", transaction);
    }
    else if (sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
    {
        CommandComplete(writer, "SELECT 0", transaction);
    }
    else
    {
        CommandComplete(writer, CommandTag(sql), transaction);
    }
}

static void Describe(
    byte[] payload,
    Dictionary<string, string> portals,
    Dictionary<string, string> statements,
    BinaryWriter writer)
{
    var kind = (char)payload[0];
    var target = ReadNullTerminated(payload[1..]);
    var sql = kind == 'P'
        ? portals.GetValueOrDefault(target, string.Empty)
        : statements.GetValueOrDefault(target, string.Empty);

    if (IsBackendTypesQuery(sql))
    {
        RowDescription(
            writer,
            ("nspname", 19, 64),
            ("oid", 26, 4),
            ("typname", 19, 64),
            ("typtype", 18, 1),
            ("typnotnull", 16, 1),
            ("elemtypoid", 26, 4));
        return;
    }

    if (sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
    {
        SimpleRowDescription(writer, integer: IsSelectOne(sql));
    }
    else
    {
        WriteByte(writer, (byte)'n'); // NoData
        WriteInt32BigEndian(writer, 4);
    }
}

static void ParseStatement(byte[] payload, Dictionary<string, string> statements)
{
    var position = 0;
    var name = ReadNullTerminatedAt(payload, ref position);
    var sql = ReadNullTerminatedAt(payload, ref position);
    statements[name] = sql;
    Log("P: " + sql.Replace("\n", " ")[..Math.Min(160, sql.Length)]);
}

static void BindPortal(byte[] payload, Dictionary<string, string> portals, Dictionary<string, string> statements)
{
    var position = 0;
    var portal = ReadNullTerminatedAt(payload, ref position);
    var statement = ReadNullTerminatedAt(payload, ref position);
    portals[portal] = statements.GetValueOrDefault(statement, string.Empty);
}

static bool IsSelectOne(string sql)
{
    return sql.Trim().Equals("SELECT 1", StringComparison.OrdinalIgnoreCase);
}

static void Log(string message)
{
    var target = Environment.GetEnvironmentVariable("STUB_LOG");
    if (string.IsNullOrEmpty(target))
    {
        return;
    }

    try
    {
        File.AppendAllText(target, DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + Environment.NewLine);
    }
    catch (IOException)
    {
        // Logging is best-effort.
    }
}

static bool IsBackendTypesQuery(string sql)
{
    // Npgsql loads the backend type map at connection bootstrap with a
    // large query over pg_type and pg_namespace; it requires at least
    // one row.
    return sql.Contains("FROM pg_type", StringComparison.OrdinalIgnoreCase);
}

static void AnswerBackendTypes(BinaryWriter writer, StubTransactionTracker transaction)
{
    // One true statement about a real built-in type (text, OID 25, a
    // base type with no element) is enough to satisfy the bootstrap;
    // Npgsql knows the standard types by OID itself.
    RowDescription(
        writer,
        ("nspname", 19, 64),      // name
        ("oid", 26, 4),           // oid
        ("typname", 19, 64),      // name
        ("typtype", 18, 1),       // "char"
        ("typnotnull", 16, 1),    // bool
        ("elemtypoid", 26, 4));   // oid, nullable
    DataRow(writer, "pg_catalog", "25", "text", "b", "f", null);
    CommandComplete(writer, "SELECT 1", transaction);
}

static string CommandTag(string sql)
{
    var trimmed = sql.Trim();
    var split = trimmed.Split(';', 2);
    var words = split[0].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (words.Length == 0)
    {
        return "SELECT";
    }

    var first = words[0].ToUpperInvariant();
    if (words.Length > 1
        && words[1].ToUpperInvariant() is "TABLE" or "INDEX" or "TYPE" or "SCHEMA" or "EXTENSION"
            or "CONSTRAINT" or "SEQUENCE" or "FUNCTION" or "ROLE" or "DATABASE" or "VIEW")
    {
        return first + " " + words[1].ToUpperInvariant();
    }

    return first;
}

static void AuthenticationOk(BinaryWriter writer)
{
    WriteByte(writer, (byte)'R');
    WriteInt32BigEndian(writer, 8);
    WriteInt32BigEndian(writer, 0);
    writer.Flush();
}

static void ParameterStatus(BinaryWriter writer, string name, string value)
{
    WriteByte(writer, (byte)'S');
    var body = Encoding.ASCII.GetBytes(name + "\0" + value + "\0");
    WriteInt32BigEndian(writer, 4 + body.Length);
    writer.Write(body);
    writer.Flush();
}

static void BackendKeyData(BinaryWriter writer, int processId, int key)
{
    WriteByte(writer, (byte)'K');
    WriteInt32BigEndian(writer, 12);
    WriteInt32BigEndian(writer, processId);
    WriteInt32BigEndian(writer, key);
    writer.Flush();
}

static void ReadyForQuery(BinaryWriter writer, StubTransactionTracker transaction)
{
    WriteByte(writer, (byte)'Z');
    WriteInt32BigEndian(writer, 5);
    WriteByte(writer, transaction.InTransaction ? (byte)'T' : (byte)'I');
    writer.Flush();
}

static void CommandComplete(BinaryWriter writer, string tag, StubTransactionTracker transaction)
{
    // The transaction status of the following ReadyForQuery follows the
    // statement: BEGIN opens one, COMMIT and ROLLBACK close it.
    if (tag.Equals("BEGIN", StringComparison.Ordinal))
    {
        transaction.InTransaction = true;
    }
    else if (tag is "COMMIT" or "ROLLBACK")
    {
        transaction.InTransaction = false;
    }

    WriteByte(writer, (byte)'C');
    var body = Encoding.ASCII.GetBytes(tag + "\0");
    WriteInt32BigEndian(writer, 4 + body.Length);
    writer.Write(body);
    writer.Flush();
}

static void RowDescription(BinaryWriter writer, params (string Name, int TypeOid, short TypeLength)[] columns)
{
    WriteByte(writer, (byte)'T');
    var length = 4 + 2;
    foreach (var column in columns)
    {
        length += Encoding.ASCII.GetByteCount(column.Name) + 1 + 18;
    }

    WriteInt32BigEndian(writer, length);
    WriteInt16BigEndian(writer, (short)columns.Length);
    foreach (var (name, typeOid, typeLength) in columns)
    {
        writer.Write(Encoding.ASCII.GetBytes(name + "\0"));
        WriteInt32BigEndian(writer, 0); // table oid
        WriteInt16BigEndian(writer, 0); // column number
        WriteInt32BigEndian(writer, typeOid); // type oid
        WriteInt16BigEndian(writer, typeLength); // type length
        WriteInt32BigEndian(writer, -1); // type modifier
        WriteInt16BigEndian(writer, 0); // text format
    }

    writer.Flush();
}

static void SimpleRowDescription(BinaryWriter writer, bool integer)
{
    // One anonymous column: int4 for the liveness probe, text for
    // everything else.
    RowDescription(writer, ("?column?", integer ? 23 : 25, integer ? (short)4 : (short)-1));
}

static void DataRow(BinaryWriter writer, params string?[] values)
{
    // Text format: each value as its ASCII bytes, null as a -1 length.
    WriteByte(writer, (byte)'D');
    var length = 4 + 2;
    foreach (var value in values)
    {
        length += 4 + (value is null ? 0 : Encoding.ASCII.GetByteCount(value));
    }

    WriteInt32BigEndian(writer, length);
    WriteInt16BigEndian(writer, (short)values.Length);
    foreach (var value in values)
    {
        if (value is null)
        {
            WriteInt32BigEndian(writer, -1);
        }
        else
        {
            WriteInt32BigEndian(writer, Encoding.ASCII.GetByteCount(value));
            writer.Write(Encoding.ASCII.GetBytes(value));
        }
    }

    writer.Flush();
}

static void ErrorResponse(BinaryWriter writer, string message)
{
    WriteByte(writer, (byte)'E');
    var body = Encoding.ASCII.GetBytes("SERROR\0C0A000\0M" + message + "\0\0");
    WriteInt32BigEndian(writer, 4 + body.Length);
    writer.Write(body);
    writer.Flush();
}

static void WriteByte(BinaryWriter writer, byte value)
{
    writer.Write(value);
}

static void WriteInt32BigEndian(BinaryWriter writer, int value)
{
    writer.Write(BinaryPrimitives.ReverseEndianness(value));
}

static void WriteInt16BigEndian(BinaryWriter writer, short value)
{
    writer.Write(BinaryPrimitives.ReverseEndianness(value));
}

static int ReadInt32BigEndian(BinaryReader reader)
{
    return BinaryPrimitives.ReadInt32BigEndian(reader.ReadBytes(4));
}

static string ReadNullTerminated(byte[] payload)
{
    var position = 0;
    return ReadNullTerminatedAt(payload, ref position);
}

static string ReadNullTerminatedAt(byte[] payload, ref int position)
{
    var end = Array.IndexOf(payload, (byte)0, position);
    if (end < 0)
    {
        end = payload.Length;
    }

    var text = Encoding.ASCII.GetString(payload, position, end - position);
    position = Math.Min(end + 1, payload.Length);
    return text;
}

static StartupBody? ReadStartupBody(BinaryReader reader)
{
    var length = ReadInt32BigEndian(reader);
    if (length is < 8 or > 1024)
    {
        return null;
    }

    var code = ReadInt32BigEndian(reader);
    var kind = code switch
    {
        80877103 => StartupKind.Secure,
        80877102 => StartupKind.Cancel,
        _ => StartupKind.Normal,
    };

    if (kind != StartupKind.Normal)
    {
        return new StartupBody(kind);
    }

    // Consume the remaining startup parameters ("user\0value\0...").
    var rest = reader.ReadBytes(length - 8);
    return new StartupBody(StartupKind.Normal);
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

    string? dataDirectory = null;
    var options = new List<string>();
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] == "-D" && i + 1 < args.Length)
        {
            dataDirectory = args[++i];
        }
        else if (args[i] == "-o" && i + 1 < args.Length)
        {
            options.AddRange(args[++i].Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
    }

    if (args.Contains("start"))
    {
        return StartServer(dataDirectory, options);
    }

    if (args.Contains("stop"))
    {
        return StopServer(dataDirectory);
    }

    return 0;
}

static int StartServer(string? dataDirectory, List<string> options)
{
    var port = 5432;
    for (var i = 0; i + 1 < options.Count; i++)
    {
        if (options[i] == "-p")
        {
            int.TryParse(options[i + 1], out port);
        }
        else if (options[i].StartsWith("-p", StringComparison.Ordinal)
            && options[i].Length > 2
            && int.TryParse(options[i][2..], out var inline))
        {
            port = inline;
        }
    }

    // Real pg_ctl launches the postgres server binary from its own
    // directory; the stub does the same with its sibling.
    var server = Path.Combine(
        AppContext.BaseDirectory,
        "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
    if (!File.Exists(server))
    {
        Console.Error.WriteLine($"pg_ctl: the server binary '{server}' does not exist");
        return 1;
    }

    var arguments = new List<string> { "--serve", "--port", port.ToString() };
    if (!string.IsNullOrEmpty(dataDirectory))
    {
        arguments.Add("--data");
        arguments.Add(dataDirectory);
    }

    try
    {
        // The server must not hold this process's stdio handles: the
        // caller reads this process's stdout to EOF, and a child (or,
        // on Windows, any grandchild) holding those handles would keep
        // that read open forever - the updater-spawn trap again.
        // On Windows, grandchildren inherit every inheritable handle
        // even when the child's own stdio is redirected, so the server
        // is launched through the shell, which starts processes
        // without handle inheritance at all. Unix execs close the
        // inherited descriptors, so the plain redirected launch is
        // enough there.
        System.Diagnostics.ProcessStartInfo startInfo;
        if (OperatingSystem.IsWindows())
        {
            startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = server,
                UseShellExecute = true,
                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
                Arguments = "--serve --port " + port
                    + (string.IsNullOrEmpty(dataDirectory) ? string.Empty : " --data \"" + dataDirectory + "\""),
            };
        }
        else
        {
            startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = server,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }

        using var _ = System.Diagnostics.Process.Start(startInfo);
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine("pg_ctl: the server did not launch: " + ex.Message);
        return 1;
    }

    // -w: wait until the port answers, like a real pg_ctl with -w.
    var deadline = DateTime.UtcNow.AddSeconds(10);
    while (DateTime.UtcNow < deadline)
    {
        using var probe = new TcpClient();
        try
        {
            if (probe.ConnectAsync(IPAddress.Loopback, port).Wait(200) && probe.Connected)
            {
                Console.Out.WriteLine("waiting for server to start... done");
                Console.Out.WriteLine("server started");
                return 0;
            }
        }
        catch (AggregateException ex) when (ex.InnerException is SocketException)
        {
            // Not listening yet; keep polling.
        }
        catch (SocketException)
        {
            // Not listening yet; keep polling.
        }

        Thread.Sleep(100);
    }

    Console.Error.WriteLine("pg_ctl: the server did not become ready");
    return 1;
}

static int StopServer(string? dataDirectory)
{
    if (string.IsNullOrEmpty(dataDirectory))
    {
        Console.Out.WriteLine("server stopped");
        return 0;
    }

    var pidFile = Path.Combine(dataDirectory, "postmaster.pid");
    if (!File.Exists(pidFile))
    {
        Console.Out.WriteLine("server stopped");
        return 0;
    }

    try
    {
        var pid = int.Parse(File.ReadAllText(pidFile).Trim());
        using var process = System.Diagnostics.Process.GetProcessById(pid);
        process.Kill(entireProcessTree: true);
    }
    catch (Exception)
    {
        // The server is already gone; a stop after a crash is a
        // success for the caller.
    }

    Console.Out.WriteLine("server stopped");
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

/// <summary>
/// The per-connection transaction state: the status byte of every
/// ReadyForQuery message must say whether the connection is inside a
/// transaction, or the client drops its transaction object.
/// </summary>
internal sealed class StubTransactionTracker
{
    /// <summary>Gets or sets a value indicating whether the connection is inside a transaction.</summary>
    public bool InTransaction { get; set; }
}

/// <summary>The decoded first message of a connection: startup, SSL request or cancel request.</summary>
/// <param name="Kind">Which of the three PostgreSQL initial messages arrived.</param>
internal readonly record struct StartupBody(StartupKind Kind);

/// <summary>The initial message kinds of the PostgreSQL protocol.</summary>
internal enum StartupKind
{
    /// <summary>A regular startup message with connection parameters.</summary>
    Normal,

    /// <summary>An SSLRequest; answered with 'N' for plain text.</summary>
    Secure,

    /// <summary>A cancellation request; the connection ends.</summary>
    Cancel,
}
