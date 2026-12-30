using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using GameStudio.Application;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Store;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// The component end-to-end path against a real local feed (the same
/// shapes FakeFeed serves): a signed catalog downloaded over HTTP with
/// a throwaway key pair, an artefact archive downloaded with hash
/// verification, installed side by side into the managed store, health
/// checked, and surfaced with the location contract (ADR 0006). Also
/// the feed-unavailable path: a 404 answer - what the default GitHub
/// URL does while the repository is private - is a quiet, recoverable
/// "no catalog" state.
/// </summary>
public class ComponentFeedEndToEndTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-feed-e2e", Guid.NewGuid().ToString("N"));
    private readonly string _privateHex;
    private readonly string _publicHex;

    public ComponentFeedEndToEndTests()
    {
        // A throwaway key pair per test class - the same seam the e2e
        // plan uses through the machine policy in scripted runs.
        var generator = new Org.BouncyCastle.Crypto.Generators.Ed25519KeyPairGenerator();
        generator.Init(new Org.BouncyCastle.Crypto.Parameters.Ed25519KeyGenerationParameters(
            new Org.BouncyCastle.Security.SecureRandom()));
        var keyPair = generator.GenerateKeyPair();
        _privateHex = Convert.ToHexString(
            ((Org.BouncyCastle.Crypto.Parameters.Ed25519PrivateKeyParameters)keyPair.Private).GetEncoded()).ToLowerInvariant();
        _publicHex = Convert.ToHexString(
            ((Org.BouncyCastle.Crypto.Parameters.Ed25519PublicKeyParameters)keyPair.Public).GetEncoded()).ToLowerInvariant();
    }

    private byte[] Sign(byte[] document)
    {
        var privateKey = new Org.BouncyCastle.Crypto.Parameters.Ed25519PrivateKeyParameters(Convert.FromHexString(_privateHex), 0);
        var signer = new Org.BouncyCastle.Crypto.Signers.Ed25519Signer();
        signer.Init(true, privateKey);
        signer.BlockUpdate(document, 0, document.Length);
        return signer.GenerateSignature();
    }

    /// <summary>
    /// A small component archive shaped like the real PostgreSQL one:
    /// tools under pgsql/bin, with the platform-appropriate executable
    /// names.
    /// </summary>
    private (byte[] Archive, string EntryPoint) CreateArtefactArchive()
    {
        var extension = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
        var staging = Path.Combine(_root, "archive-source");
        var bin = Path.Combine(staging, "pgsql", "bin");
        Directory.CreateDirectory(bin);
        foreach (var tool in new[] { "postgres", "initdb", "pg_ctl", "psql" })
        {
            File.WriteAllText(Path.Combine(bin, tool + extension), "stub");
        }

        using var sha = SHA256.Create();
        var bytes = File.ReadAllBytes(Path.Combine(bin, "pg_ctl" + extension));

        var archivePath = Path.Combine(_root, "artefact.zip");
        System.IO.Compression.ZipFile.CreateFromDirectory(staging, archivePath);
        return (File.ReadAllBytes(archivePath), "pgsql/bin/postgres" + extension);
    }

    [Fact]
    public async Task A_signed_catalog_installs_and_health_checks_the_component()
    {
        var (archive, entryPoint) = CreateArtefactArchive();
        var hash = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();

        using var server = new LocalHttpServer(archive, "/artefact.zip");

        // The catalog: the same document shape the CatalogBuilder emits.
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "description": "The project database.",
            "versions": [{
              "version": "16.4.0",
              "licence": "PostgreSQL Licence",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
                "url": "{{server.DocumentUrl}}",
                "sha256": "{{hash}}",
                "size": {{archive.Length}},
                "archiveType": "zip",
                "entryPoint": "{{entryPoint.Replace("\\", "\\\\")}}"
              }],
              "healthCheck": { "path": "bin/pg_ctl", "arguments": [ "--version" ] }
            }]
          }]
        }
        """;
        var catalogBytes = Encoding.UTF8.GetBytes(catalogJson);
        var signature = Sign(catalogBytes);
        server.RegisterContent("/component-catalog.json", catalogBytes);
        server.RegisterContent("/component-catalog.json.sig", signature);

        // The health check runs the installed pg_ctl; the process runner
        // is scripted for it.
        var runner = new FakeProcessRunner();
        var installedPgCtl = Path.Combine(
            _root, "components", "postgresql", "16.4.0", "pgsql", "bin",
            "pg_ctl" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        runner.On(installedPgCtl, _ => new ProcessResult(0, "pg_ctl (PostgreSQL) 16.4", string.Empty, TimedOut: false));

        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4 <17"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.Always,
            Detect: null,
            HealthCheck: new HealthCheck("bin/pg_ctl", ["--version"])));

        var service = new ComponentService(
            manifest,
            CatalogFeed.CreateLoader(null, _ => server.BaseUrl + "/component-catalog.json"),
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            runner);

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal("postgresql", status.Id);
        Assert.Equal("16.4.0", status.Version);
        Assert.Equal(ComponentOrigin.Managed, status.Origin);
        Assert.NotNull(status.Path);
        Assert.NotNull(status.BinDirectory);
        Assert.EndsWith(
            Path.Combine("postgresql", "16.4.0"),
            status.Path!,
            StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(
            Path.Combine("pgsql", "bin"),
            status.BinDirectory!,
            StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(installedPgCtl), "the component is installed on disk");
        Assert.True(server.RequestsServed >= 2, "the catalog and the artefact were both fetched");

        // A second reconciliation resolves from the store: zero new
        // downloads.
        var requestsBefore = server.RequestsServed;
        var again = await service.ReconcileAsync(DatabaseMode.Managed, CancellationToken.None);
        Assert.True(Assert.Single(again).IsUsable);
        Assert.Equal(requestsBefore, server.RequestsServed);
    }

    [Fact]
    public async Task A_tampered_catalog_is_rejected_as_if_absent()
    {
        var (archive, entryPoint) = CreateArtefactArchive();
        var hash = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        using var server = new LocalHttpServer(archive, "/artefact.zip");

        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "16.4.0",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
                "url": "{{server.DocumentUrl}}",
                "sha256": "{{hash}}",
                "size": {{archive.Length}},
                "archiveType": "zip",
                "entryPoint": "{{entryPoint.Replace("\\", "\\\\")}}"
              }]
            }]
          }]
        }
        """;
        var catalogBytes = Encoding.UTF8.GetBytes(catalogJson);
        var wrongKeySignature = Sign(catalogBytes);
        // Signed by this class's key but verified with a DIFFERENT key.
        var otherGenerator = new Org.BouncyCastle.Crypto.Generators.Ed25519KeyPairGenerator();
        otherGenerator.Init(new Org.BouncyCastle.Crypto.Parameters.Ed25519KeyGenerationParameters(
            new Org.BouncyCastle.Security.SecureRandom()));
        var otherPublic = Convert.ToHexString(
            ((Org.BouncyCastle.Crypto.Parameters.Ed25519PublicKeyParameters)otherGenerator.GenerateKeyPair().Public).GetEncoded()).ToLowerInvariant();

        server.RegisterContent("/component-catalog.json", catalogBytes);
        server.RegisterContent("/component-catalog.json.sig", wrongKeySignature);

        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4 <17"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.Always,
            Detect: null,
            HealthCheck: null));

        var service = new ComponentService(
            manifest,
            CatalogFeed.CreateLoader(null, _ => server.BaseUrl + "/component-catalog.json"),
            new Ed25519CatalogVerifier(otherPublic),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.False(status.IsUsable);
        Assert.Contains("download list", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_404_feed_is_a_quiet_recoverable_state()
    {
        var (archive, _) = CreateArtefactArchive();
        // A server that answers 404 for everything but the artefact path
        // it was constructed with: the catalog URLs are absent.
        using var server = new LocalHttpServer(archive, "/artefact.zip");

        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4 <17"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.Always,
            Detect: null,
            HealthCheck: null));

        var service = new ComponentService(
            manifest,
            CatalogFeed.CreateLoader(null, _ => server.BaseUrl + "/component-catalog.json"),
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.False(status.IsUsable);
        // A missing feed is quiet and recoverable: the plain-language
        // message says what is possible instead of naming internals.
        Assert.Contains("download list", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ResolveUrl_prefers_policy_then_environment_then_the_default()
    {
        Assert.Equal(
            "https://mirror.internal/catalog.json",
            CatalogFeed.ResolveUrl(
                new MachinePolicy(null, null, null, null, null, null, null, null, null, null, null, ComponentCatalogUrl: "https://mirror.internal/catalog.json"),
                _ => "https://env/catalog.json"));

        Assert.Equal(
            "https://env/catalog.json",
            CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "https://env/catalog.json"));

        Assert.Equal(
            CatalogFeed.DefaultCatalogUrl,
            CatalogFeed.ResolveUrl(MachinePolicy.None, _ => null));
    }

    [Fact]
    public void ResolveUrl_accepts_https_and_the_loopback_test_feed_only()
    {
        // The feed a machine reads must come over TLS, except for the
        // loopback interface, which serves the local test feed.
        Assert.Equal(
            "http://127.0.0.1:8099/component-catalog.json",
            CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "http://127.0.0.1:8099/component-catalog.json"));
        Assert.Equal(
            "http://localhost:8099/component-catalog.json",
            CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "http://localhost:8099/component-catalog.json"));
    }

    [Fact]
    public void ResolveUrl_refuses_plain_http_to_a_remote_host()
    {
        Assert.Null(CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "http://mirror.internal/catalog.json"));
    }

    [Fact]
    public void ResolveUrl_refuses_file_and_ftp_schemes()
    {
        Assert.Null(CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "file:///srv/catalog.json"));
        Assert.Null(CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "ftp://mirror.internal/catalog.json"));
    }

    [Fact]
    public void ResolveUrl_refuses_an_unparseable_url()
    {
        Assert.Null(CatalogFeed.ResolveUrl(MachinePolicy.None, _ => "not a url at all"));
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
