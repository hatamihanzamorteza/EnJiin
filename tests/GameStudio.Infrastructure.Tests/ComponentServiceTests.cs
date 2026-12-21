using System.Security.Cryptography;
using GameStudio.Application;
using GameStudio.Components.Acquisition;
using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Components.Tests.Fakes;
using GameStudio.Infrastructure.Components;
using GameStudio.Platform.Policy;
using GameStudio.Platform.Processes;
using Xunit;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Reconciliation end to end: the requirements manifest misses, the
/// signed catalog is loaded and verified, the artefact is downloaded
/// from a real local HTTP server, installed, health-checked and kept by
/// the garbage collector.
/// </summary>
public class ComponentServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-service-tests", Guid.NewGuid().ToString("N"));
    private readonly string _privateHex;
    private readonly string _publicHex;

    public ComponentServiceTests()
    {
        // A dedicated key pair per test class; the production public key
        // is embedded by the host, here it is supplied directly.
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

    [Fact]
    public async Task Reconcile_acquires_a_missing_component_from_the_signed_catalog()
    {
        // A raw artefact served by a real local server.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4 <18"),
            Required: true,
            Description: "The project database."));

        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "linux-x64",
                "url": "{{server.DocumentUrl}}",
                "sha256": "{{hash}}",
                "size": {{document.Length}},
                "archiveType": "raw",
                "entryPoint": "postgres-bin"
              }]
            }]
          }]
        }
        """;
        var catalogBytes = System.Text.Encoding.UTF8.GetBytes(catalogJson);

        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, Sign(catalogBytes))),
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner(),
            options: new AcquisitionOptions(AttemptsPerUrl: 2, RetryDelay: TimeSpan.FromMilliseconds(10)));

        var statuses = await service.ReconcileAsync(CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal("postgresql", status.Id);
        Assert.Equal("17.5.0", status.Version);
        Assert.Equal(ComponentOrigin.Managed, status.Origin);
        Assert.True(File.Exists(Path.Combine(status.Path!, "postgres-bin")));
    }

    [Fact]
    public async Task Reconcile_reports_a_tampered_catalog_as_unusable()
    {
        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4"),
            Required: true,
            Description: "The project database."));

        var catalogBytes = "{}"u8.ToArray(); // never even parsed
        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, new byte[64])),
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.False(status.IsUsable);
        Assert.Contains("catalog", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reconcile_respects_the_offline_policy()
    {
        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4"),
            Required: true,
            Description: "The project database."));

        CatalogDocument? neverLoaded = null;
        var service = new ComponentService(
            manifest,
            _ =>
            {
                neverLoaded = new CatalogDocument("x"u8.ToArray(), new byte[64]);
                return Task.FromResult<CatalogDocument?>(neverLoaded);
            },
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            new MachinePolicy(
                SchemaVersion: 1, UpdateMode: null, UpdateChannel: null, UpdateFeedUrl: null,
                ComponentMirrorUrl: null, ProxyUrl: null, Offline: true,
                StateRoot: null, ComponentsRoot: null, WorkspaceRoot: null, PinnedComponents: null),
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.False(status.IsUsable);
        Assert.Contains("offline", status.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("import", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reconcile_uses_the_managed_store_before_downloading()
    {
        var document = new byte[512];
        using var server = new LocalHttpServer(document);

        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4"),
            Required: true,
            Description: "The project database."));

        var componentsRoot = Path.Combine(_root, "components");
        var store = new GameStudio.Components.Store.ManagedComponentStore(componentsRoot);
        var version = ComponentVersion.Parse("16.9.2");
        store.Register(new GameStudio.Components.Store.StoredComponent(
            ComponentId.Parse("postgresql"), version, GameStudio.Components.Store.ComponentSource.Acquired,
            "postgres-bin", DateTimeOffset.UtcNow));
        Directory.CreateDirectory(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version));
        File.WriteAllText(Path.Combine(store.GetInstallDirectory(ComponentId.Parse("postgresql"), version), "postgres-bin"), "installed");

        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(null),
            new Ed25519CatalogVerifier(_publicHex),
            componentsRoot,
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(CancellationToken.None);

        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal("16.9.2", status.Version);
        Assert.Equal(ComponentOrigin.Managed, status.Origin);
        Assert.Equal(0, server.RequestsServed);
    }

    [Fact]
    public async Task Import_makes_a_component_usable_without_network()
    {
        var manifest = RequirementsManifest.Create(new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4"),
            Required: true,
            Description: "The project database."));

        var source = Path.Combine(_root, "bundle");
        Directory.CreateDirectory(Path.Combine(source, "bin"));
        File.WriteAllText(Path.Combine(source, "bin", "postgres"), "binary");

        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(null),
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var import = await service.ImportAsync("postgresql", "16.4.0", source, "bin/postgres", CancellationToken.None);

        Assert.True(import.IsUsable, import.Message);
        Assert.True(File.Exists(Path.Combine(import.Path!, "bin", "postgres")));

        // The imported version now satisfies reconciliation.
        var statuses = await service.ReconcileAsync(CancellationToken.None);
        Assert.True(Assert.Single(statuses).IsUsable);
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
