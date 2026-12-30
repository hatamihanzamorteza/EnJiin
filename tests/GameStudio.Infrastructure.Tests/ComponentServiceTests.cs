using System.Runtime.InteropServices;
using System.Security.Cryptography;
using GameStudio.Application;
using GameStudio.Components.Acquisition;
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
/// Reconciliation end to end: the requirements manifest misses, the
/// signed catalog is loaded and verified, the artefact is downloaded
/// from a real local HTTP server, installed, health-checked and kept by
/// the garbage collector. Also the conditional-requirement behaviour:
/// external mode starts with zero components, managed mode without a
/// usable PostgreSQL degrades to a recoverable state, and a PostgreSQL
/// on the PATH is discovered and reused with no catalog at all.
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

    /// <summary>
    /// A manifest requirement conditioned on the managed database, with
    /// detection rules for all three operating systems, mirroring the
    /// shipped postgresql requirement. No health check: the post-install
    /// health-check command itself is covered by the acquirer tests.
    /// </summary>
    private static ComponentRequirement PostgresRequirement()
    {
        var detect = new Dictionary<string, DetectRule>(StringComparer.Ordinal)
        {
            ["windows"] = new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            ["linux"] = new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
            ["osx"] = new DetectRule("postgres", [], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+(\.\d+)?)"),
        };

        return new ComponentRequirement(
            ComponentId.Parse("postgresql"),
            ComponentKind.Service,
            VersionRange.Parse(">=16.4 <18"),
            Required: true,
            Description: "The project database.",
            Condition: ComponentCondition.ManagedDatabase,
            Detect: detect,
            HealthCheck: null);
    }

    [Fact]
    public async Task Reconcile_acquires_a_missing_component_from_the_signed_catalog()
    {
        // A raw artefact served by a real local server, cataloged for the
        // platform the test runs on.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var manifest = RequirementsManifest.Create(PostgresRequirement());

        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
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

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal("postgresql", status.Id);
        Assert.Equal("17.5.0", status.Version);
        Assert.Equal(ComponentOrigin.Managed, status.Origin);
        Assert.True(File.Exists(Path.Combine(status.Path!, "postgres-bin")));
    }

    [Fact]
    public async Task Reconcile_skips_conditional_requirements_in_external_database_mode()
    {
        // External mode: the postgresql requirement does not apply, the
        // catalog is never even loaded, and the run needs zero components.
        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogLoaded = false;

        var service = new ComponentService(
            manifest,
            _ =>
            {
                catalogLoaded = true;
                return Task.FromResult<CatalogDocument?>(new CatalogDocument("x"u8.ToArray(), new byte[64]));
            },
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(DatabaseMode.External, CancellationToken.None);

        Assert.Empty(statuses);
        Assert.False(catalogLoaded);
    }

    [Fact]
    public async Task Reconcile_without_catalog_or_discovery_reports_a_recoverable_state()
    {
        // Managed mode with nothing on the machine and no catalog: a
        // status the startup pipeline turns into the recovery window,
        // never a crash.
        var manifest = RequirementsManifest.Create(PostgresRequirement());

        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(null),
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
        Assert.Contains("download list", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reconcile_discovers_a_postgresql_on_the_process_path_without_a_catalog()
    {
        // No catalog, no store: a fake postgres answering on the PATH is
        // discovered, validated and reused; nothing is downloaded.
        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var pathDirectory = Path.Combine(_root, "on-path");
        Directory.CreateDirectory(pathDirectory);
        var executable = Path.Combine(pathDirectory, "postgres" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        File.WriteAllText(executable, "stub");

        var runner = new FakeProcessRunner();
        runner.On(executable, _ => new ProcessResult(0, "postgres (PostgreSQL) 16.4.2", string.Empty, TimedOut: false));

        var original = Environment.GetEnvironmentVariable("PATH");

        // Two test classes in this assembly mutate the process PATH;
        // they serialize on the shared gate instead of racing (xunit
        // runs classes in parallel).
        await EnvPathGate.Lock.WaitAsync();
        try
        {
            Environment.SetEnvironmentVariable("PATH", pathDirectory);

            var service = new ComponentService(
                manifest,
                _ => Task.FromResult<CatalogDocument?>(null),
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
            Assert.Equal("16.4.2", status.Version);
            Assert.Equal(ComponentOrigin.External, status.Origin);
            Assert.Equal(pathDirectory, status.Path, StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", original);
            EnvPathGate.Lock.Release();
        }
    }

    [Fact]
    public async Task Reconcile_reports_a_tampered_catalog_as_unusable()
    {
        var manifest = RequirementsManifest.Create(PostgresRequirement());

        var catalogBytes = "{}"u8.ToArray(); // never even parsed
        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, new byte[64])),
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
        Assert.Contains("download list", status.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Reconcile_respects_the_offline_policy()
    {
        var manifest = RequirementsManifest.Create(PostgresRequirement());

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

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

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

        var manifest = RequirementsManifest.Create(PostgresRequirement());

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

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
        Assert.Equal("16.9.2", status.Version);
        Assert.Equal(ComponentOrigin.Managed, status.Origin);
        Assert.Equal(0, server.RequestsServed);
    }

    [Fact]
    public async Task Import_makes_a_component_usable_without_network()
    {
        var manifest = RequirementsManifest.Create(PostgresRequirement());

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
        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));
        Assert.True(Assert.Single(statuses).IsUsable);
    }

    [Fact]
    public async Task Plan_reports_a_download_with_the_catalog_size_and_never_installs()
    {
        // Nothing on the machine, a signed catalog offering the current
        // platform: the plan says what would download and how large it
        // is, and no file appears anywhere.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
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
        var componentsRoot = Path.Combine(_root, "plan-download-components");

        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, Sign(catalogBytes))),
            new Ed25519CatalogVerifier(_publicHex),
            componentsRoot,
            MachinePolicy.None,
            new FakeProcessRunner());

        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);

        var plan = Assert.Single(plans);
        Assert.Equal(ComponentPlanState.WillDownload, plan.State);
        Assert.Equal("postgresql", plan.Id);
        Assert.Equal("17.5.0", plan.Version);
        Assert.Equal(document.Length, plan.DownloadSizeBytes);
        Assert.Contains("17.5.0", plan.Message, StringComparison.Ordinal);
        Assert.True(
            !Directory.Exists(componentsRoot)
                || !Directory.EnumerateFileSystemEntries(componentsRoot).Any(),
            "a plan must not install anything");
        Assert.Equal(0, server.RequestsServed);
    }

    [Fact]
    public async Task Reconcile_never_installs_an_older_version_than_the_machine_already_holds()
    {
        // Anti-rollback: the index records 17.12.0 (its directory is
        // gone, so it is not usable and reconciliation must act), but
        // the catalog only offers 17.5.0. The older version is refused
        // with a plain explanation - never installed over a newer one.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var componentsRoot = Path.Combine(_root, "rollback-components");
        var store = new ManagedComponentStore(componentsRoot);
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.12.0"),
            ComponentSource.Acquired,
            "postgres-bin",
            DateTimeOffset.UtcNow));

        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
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
            componentsRoot,
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.False(status.IsUsable);
        Assert.Contains("never rolls back", status.Message, StringComparison.Ordinal);
        Assert.Equal(0, server.RequestsServed);
    }

    [Fact]
    public async Task Reconcile_installs_a_newer_version_than_the_machine_already_holds()
    {
        // The same flow one release later - the store holds 17.5.0,
        // the catalog offers 17.12.0 - proceeds normally.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var componentsRoot = Path.Combine(_root, "forward-components");
        var store = new ManagedComponentStore(componentsRoot);
        store.Register(new StoredComponent(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            ComponentSource.Acquired,
            "postgres-bin",
            DateTimeOffset.UtcNow));

        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.12.0",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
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
            componentsRoot,
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));

        var status = Assert.Single(statuses);
        Assert.True(status.IsUsable, status.Message);
    }

    [Fact]
    public async Task Plan_names_the_Rosetta_translation_for_an_arm64_Mac()
    {
        // The only macOS PostgreSQL binaries anyone publishes are x64;
        // an arm64 Mac still gets the managed download through Rosetta,
        // and the plan says so in plain words.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "osx-x64",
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
            Path.Combine(_root, "plan-rosetta-components"),
            MachinePolicy.None,
            new FakeProcessRunner(),
            runtimeIdProvider: () => "osx-arm64");

        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);

        var plan = Assert.Single(plans);
        Assert.Equal(ComponentPlanState.WillDownload, plan.State);
        Assert.Contains("Rosetta", plan.Message, StringComparison.Ordinal);
        Assert.Equal(0, server.RequestsServed);
    }

    [Fact]
    public async Task Plan_makes_no_architecture_note_for_a_native_artefact()
    {
        // The same machine shape, but the artefact matches it: nothing
        // about Rosetta belongs in the message.
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "osx-arm64",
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
            Path.Combine(_root, "plan-native-components"),
            MachinePolicy.None,
            new FakeProcessRunner(),
            runtimeIdProvider: () => "osx-arm64");

        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);

        var plan = Assert.Single(plans);
        Assert.Equal(ComponentPlanState.WillDownload, plan.State);
        Assert.DoesNotContain("Rosetta", plan.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plan_reports_not_needed_in_external_database_mode_without_loading_the_catalog()
    {
        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogLoaded = false;

        var service = new ComponentService(
            manifest,
            _ =>
            {
                catalogLoaded = true;
                return Task.FromResult<CatalogDocument?>(new CatalogDocument("x"u8.ToArray(), new byte[64]));
            },
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "plan-external-components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var plans = await service.PlanAsync(DatabaseMode.External, CancellationToken.None);

        var plan = Assert.Single(plans);
        Assert.Equal(ComponentPlanState.NotNeeded, plan.State);
        Assert.Null(plan.Version);
        Assert.False(catalogLoaded);
    }

    [Fact]
    public async Task Plan_reports_found_existing_after_a_managed_install()
    {
        var document = new byte[2048];
        Random.Shared.NextBytes(document);
        using var server = new LocalHttpServer(document);
        var hash = Convert.ToHexString(SHA256.HashData(document)).ToLowerInvariant();

        var manifest = RequirementsManifest.Create(PostgresRequirement());
        var catalogJson = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [{
                "runtimeId": "{{RuntimeInformation.RuntimeIdentifier}}",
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
        var componentsRoot = Path.Combine(_root, "plan-found-components");
        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(new CatalogDocument(catalogBytes, Sign(catalogBytes))),
            new Ed25519CatalogVerifier(_publicHex),
            componentsRoot,
            MachinePolicy.None,
            new FakeProcessRunner());

        var statuses = await service.ReconcileAsync(
            DatabaseMode.Managed,
            CancellationToken.None,
            new ComponentReconcileOptions(DownloadExplicitlyRequested: true));
        Assert.True(Assert.Single(statuses).IsUsable);

        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);

        var plan = Assert.Single(plans);
        Assert.Equal(ComponentPlanState.FoundExisting, plan.State);
        Assert.Equal("17.5.0", plan.Version);
        Assert.Equal(ComponentOrigin.Managed, plan.Origin);
        Assert.NotNull(plan.Path);
        Assert.Null(plan.DownloadSizeBytes);
    }

    [Fact]
    public async Task Plan_without_a_catalog_offers_the_offline_options_in_plain_words()
    {
        var manifest = RequirementsManifest.Create(PostgresRequirement());

        var service = new ComponentService(
            manifest,
            _ => Task.FromResult<CatalogDocument?>(null),
            new Ed25519CatalogVerifier(_publicHex),
            Path.Combine(_root, "plan-unavailable-components"),
            MachinePolicy.None,
            new FakeProcessRunner());

        var plans = await service.PlanAsync(DatabaseMode.Managed, CancellationToken.None);

        var plan = Assert.Single(plans);
        Assert.Equal(ComponentPlanState.NotAvailable, plan.State);
        // The old sentence "The component catalog could not be loaded or
        // verified" is gone: the plan says plainly what is possible now.
        Assert.DoesNotContain("catalog", plan.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no download list", plan.Message, StringComparison.Ordinal);
        Assert.Contains("import", plan.Message, StringComparison.Ordinal);
        Assert.Contains("an existing installation", plan.Message, StringComparison.Ordinal);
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
