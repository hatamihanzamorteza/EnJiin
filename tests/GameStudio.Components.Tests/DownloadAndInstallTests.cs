using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Model;
using GameStudio.Components.Store;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Platform.Locks;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Components.Tests;

/// <summary>
/// Install pipeline tests against a real local HTTP server: downloads,
/// resume, hash verification, mirror failover, retries, crash residue,
/// atomic installs and archive safety.
/// </summary>
public class DownloadAndInstallTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-acquire-tests", Guid.NewGuid().ToString("N"));

    private static byte[] Document(int length = 4096)
    {
        var bytes = new byte[length];
        Random.Shared.NextBytes(bytes);
        return bytes;
    }

    private static string Sha256Hex(byte[] bytes)
    {
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    private ManagedComponentStore NewStore()
    {
        return new ManagedComponentStore(Path.Combine(_root, "components"));
    }

    private ComponentAcquirer NewAcquirer(ManagedComponentStore store, IDownloadTransport transport, AcquisitionOptions? options = null)
    {
        return new ComponentAcquirer(
            store,
            transport,
            new FakeProcessRunner(),
            options ?? new AcquisitionOptions(AttemptsPerUrl: 2, RetryDelay: TimeSpan.FromMilliseconds(10), StallTimeout: TimeSpan.FromSeconds(5), OpenTimeout: TimeSpan.FromSeconds(5)));
    }

    private static CatalogArtefact RawArtefact(string url, byte[] document)
    {
        return new CatalogArtefact(
            "linux-x64",
            url,
            [],
            Sha256Hex(document),
            document.Length,
            ArchiveType.Raw,
            "postgres-bin");
    }

    private static CatalogArtefact ZipArtefact(string url, byte[] archive)
    {
        return new CatalogArtefact(
            "linux-x64",
            url,
            [],
            Sha256Hex(archive),
            archive.Length,
            ArchiveType.Zip,
            "bin/postgres-bin");
    }

    private static byte[] ZipOf(params (string Name, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    [Fact]
    public async Task Install_downloads_verifies_and_installs_a_raw_artefact()
    {
        using var server = new LocalHttpServer(Document());
        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");

        var result = await acquirer.InstallAsync(id, version, RawArtefact(server.DocumentUrl, server.ServedDocument()), CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
        var installPath = Path.Combine(store.Root, "postgresql", "17.5.0");
        Assert.Equal(installPath, result.InstallPath);
        Assert.True(File.Exists(Path.Combine(installPath, "postgres-bin")));
        Assert.NotNull(store.Find(id, version));
    }

    [Fact]
    public async Task Install_is_idempotent_when_the_version_exists()
    {
        using var server = new LocalHttpServer(Document());
        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        var artefact = RawArtefact(server.DocumentUrl, server.ServedDocument());

        var first = await acquirer.InstallAsync(id, version, artefact, CancellationToken.None);
        var second = await acquirer.InstallAsync(id, version, artefact, CancellationToken.None);

        Assert.Equal(InstallOutcome.Installed, first.Outcome);
        Assert.Equal(InstallOutcome.AlreadyInstalled, second.Outcome);
    }

    [Fact]
    public async Task Install_resumes_from_a_leftover_part_file()
    {
        using var server = new LocalHttpServer(Document(8192));
        var store = NewStore();
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        var document = server.ServedDocument();

        // Simulate a killed download: half the document already staged.
        var staging = store.GetStagingDirectory(id, version);
        await File.WriteAllBytesAsync(Path.Combine(staging, "download.part"), document[..4096]);

        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var result = await acquirer.InstallAsync(id, version, RawArtefact(server.DocumentUrl, document), CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
        Assert.True(server.RangeRequestsServed > 0, "the server must have seen a range request");
    }

    [Fact]
    public async Task Install_fails_when_the_hash_does_not_match()
    {
        var document = Document();
        using var server = new LocalHttpServer(document);
        // Serve different bytes than the artefact promises.
        server.RegisterContent("/artefact", server.CorruptedDocument());

        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var artefact = RawArtefact(server.DocumentUrl, document);

        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            artefact,
            CancellationToken.None);

        Assert.Equal(InstallOutcome.HashMismatch, result.Outcome);
        Assert.Null(store.Find(ComponentId.Parse("postgresql"), ComponentVersion.Parse("17.5.0")));
    }

    [Fact]
    public async Task Install_fails_over_to_a_mirror_when_the_primary_fails()
    {
        var document = Document();
        using var primary = new LocalHttpServer(document, "/primary");
        using var mirror = new LocalHttpServer(document, "/mirror");
        primary.FailNextRequests(2);

        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var artefact = new CatalogArtefact(
            "linux-x64",
            primary.BaseUrl + "/primary",
            [mirror.BaseUrl + "/mirror"],
            Sha256Hex(document),
            document.Length,
            ArchiveType.Raw,
            "postgres-bin");

        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            artefact,
            CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
    }

    [Fact]
    public async Task Install_retries_a_transient_connection_failure()
    {
        var document = Document();
        using var server = new LocalHttpServer(document);
        server.FailNextRequests(1);

        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            RawArtefact(server.DocumentUrl, document),
            CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
    }

    [Fact]
    public async Task Install_fails_clearly_when_no_source_delivers()
    {
        using var server = new LocalHttpServer(Document());
        server.FailNextRequests(int.MaxValue);

        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            RawArtefact(server.DocumentUrl, Document()),
            CancellationToken.None);

        Assert.Equal(InstallOutcome.DownloadFailed, result.Outcome);
        Assert.NotNull(result.Message);
    }

    [Fact]
    public async Task Install_reports_a_busy_lock_when_another_process_installs()
    {
        using var server = new LocalHttpServer(Document());
        var store = NewStore();
        var id = ComponentId.Parse("postgresql");
        var lockDirectory = Path.Combine(store.Root, ".locks");
        using var held = CrossProcessLock.TryAcquire(lockDirectory, $"install-{id.Value}");

        Assert.NotNull(held);
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var result = await acquirer.InstallAsync(
            id,
            ComponentVersion.Parse("17.5.0"),
            RawArtefact(server.DocumentUrl, server.ServedDocument()),
            CancellationToken.None);

        Assert.Equal(InstallOutcome.LockBusy, result.Outcome);
    }

    [Fact]
    public async Task Install_cleans_staging_residue_from_a_killed_process()
    {
        using var server = new LocalHttpServer(Document());
        var store = NewStore();
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");

        // Residue from a previous killed run.
        var residue = store.GetStagingDirectory(id, version);
        Directory.CreateDirectory(Path.Combine(residue, "extract"));
        File.WriteAllText(Path.Combine(residue, "extract", "junk"), "half installed");

        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var result = await acquirer.InstallAsync(id, version, RawArtefact(server.DocumentUrl, server.ServedDocument()), CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
        Assert.False(Directory.Exists(residue), "staging must be gone after a successful install");
    }

    [Fact]
    public async Task Install_extracts_a_zip_archive()
    {
        var archive = ZipOf(
            ("bin/postgres-bin", "#!/bin/sh\necho postgres\n"),
            ("README", "PostgreSQL 17.5"));
        using var server = new LocalHttpServer(archive);
        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");

        var result = await acquirer.InstallAsync(id, version, ZipArtefact(server.DocumentUrl, archive), CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
        Assert.True(File.Exists(Path.Combine(result.InstallPath!, "bin", "postgres-bin")));
        Assert.True(File.Exists(Path.Combine(result.InstallPath!, "README")));
    }

    [Fact]
    public async Task Install_rejects_an_archive_that_escapes_the_install_directory()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("../evil.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("escapes");
        }

        var archive = stream.ToArray();
        using var server = new LocalHttpServer(archive);
        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());

        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            ZipArtefact(server.DocumentUrl, archive),
            CancellationToken.None);

        Assert.Equal(InstallOutcome.ExtractionFailed, result.Outcome);
        Assert.False(File.Exists(Path.Combine(store.Root, "evil.txt")));
    }

    [Fact]
    public async Task Install_rejects_an_archive_with_an_absolute_entry()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("/absolute-path.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("absolute");
        }

        var archive = stream.ToArray();
        using var server = new LocalHttpServer(archive);
        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());

        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            ZipArtefact(server.DocumentUrl, archive),
            CancellationToken.None);

        Assert.Equal(InstallOutcome.ExtractionFailed, result.Outcome);
    }

    [Fact]
    public async Task Install_fails_when_the_entry_point_is_missing()
    {
        var archive = ZipOf(("wrong-file", "no entry point here"));
        using var server = new LocalHttpServer(archive);
        var store = NewStore();
        var acquirer = NewAcquirer(store, new HttpDownloadTransport());

        var result = await acquirer.InstallAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            ZipArtefact(server.DocumentUrl, archive),
            CancellationToken.None);

        Assert.Equal(InstallOutcome.ExtractionFailed, result.Outcome);
    }

    [Fact]
    public async Task Import_installs_from_a_local_directory_offline()
    {
        var store = NewStore();
        var acquirer = NewAcquirer(store, new ScriptedTransport());
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        var source = Path.Combine(_root, "offline-bundle");
        Directory.CreateDirectory(Path.Combine(source, "bin"));
        await File.WriteAllTextAsync(Path.Combine(source, "bin", "postgres"), "binary");

        var result = await acquirer.ImportAsync(id, version, source, ArchiveType.Raw, "bin/postgres", CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
        Assert.True(File.Exists(Path.Combine(store.GetInstallDirectory(id, version), "bin", "postgres")));
        Assert.Equal(ComponentSource.Imported, store.Find(id, version)!.Source);
    }

    [Fact]
    public async Task Import_rejects_a_missing_source()
    {
        var store = NewStore();
        var acquirer = NewAcquirer(store, new ScriptedTransport());

        var result = await acquirer.ImportAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            Path.Combine(_root, "does-not-exist"),
            ArchiveType.Raw,
            "bin/postgres",
            CancellationToken.None);

        Assert.Equal(InstallOutcome.ExtractionFailed, result.Outcome);
    }

    [Fact]
    public async Task Import_installs_from_a_local_zip_offline()
    {
        Directory.CreateDirectory(_root);
        var archive = ZipOf(("bin/postgres", "binary"));
        var archivePath = Path.Combine(_root, "bundle.zip");
        await File.WriteAllBytesAsync(archivePath, archive);

        var store = NewStore();
        var acquirer = NewAcquirer(store, new ScriptedTransport());

        var result = await acquirer.ImportAsync(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            archivePath,
            ArchiveType.Zip,
            "bin/postgres",
            CancellationToken.None);

        Assert.True(result.IsUsable, result.Message);
    }

    [Fact]
    public async Task HealthCheck_runs_the_catalog_command()
    {
        var store = NewStore();
        var runner = new FakeProcessRunner();
        var acquirer = new ComponentAcquirer(store, new ScriptedTransport(), runner);
        var installPath = Path.Combine(_root, "installed");
        var executable = Path.Combine(installPath, "bin", "pg_ctl");
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        await File.WriteAllTextAsync(executable, "stub");
        runner.On(executable, _ => new ProcessResult(0, "server is running", string.Empty, TimedOut: false));

        var healthy = await acquirer.RunHealthCheckAsync(
            installPath,
            Path.GetDirectoryName(executable)!,
            new HealthCheck("bin/pg_ctl", ["status"]));

        Assert.True(healthy);
    }

    [Fact]
    public async Task HealthCheck_fails_when_the_command_fails()
    {
        var store = NewStore();
        var runner = new FakeProcessRunner();
        var acquirer = new ComponentAcquirer(store, new ScriptedTransport(), runner);
        var installPath = Path.Combine(_root, "installed");
        var executable = Path.Combine(installPath, "bin", "pg_ctl");
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        await File.WriteAllTextAsync(executable, "stub");
        runner.On(executable, _ => new ProcessResult(1, string.Empty, "no server running", TimedOut: false));

        var healthy = await acquirer.RunHealthCheckAsync(
            installPath,
            Path.GetDirectoryName(executable)!,
            new HealthCheck("bin/pg_ctl", ["status"]));

        Assert.False(healthy);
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
