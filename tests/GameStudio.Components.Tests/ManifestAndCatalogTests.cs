using GameStudio.Components.Catalog;
using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using Xunit;

namespace GameStudio.Components.Tests;

public class RequirementsManifestTests
{
    [Fact]
    public void Parse_reads_a_valid_manifest()
    {
        const string json = """
        {
          "schemaVersion": 2,
          "requirements": [
            {
              "id": "postgresql",
              "kind": "service",
              "range": ">=16.4 <18",
              "required": true,
              "condition": "managed-database",
              "description": "The project database.",
              "detect": {
                "linux": {
                  "executableName": "postgres",
                  "pathCandidates": ["/usr/lib/postgresql/17/bin"],
                  "versionArguments": ["--version"],
                  "versionPattern": "postgres \\(PostgreSQL\\) (\\d+\\.\\d+)"
                }
              },
              "healthCheck": { "path": "bin/pg_ctl", "arguments": ["--version"] }
            }
          ]
        }
        """;

        var manifest = RequirementsManifest.Parse(json);

        var requirement = Assert.Single(manifest.Requirements);
        Assert.Equal("postgresql", requirement.Id.Value);
        Assert.Equal(ComponentKind.Service, requirement.Kind);
        Assert.True(requirement.Required);
        Assert.True(requirement.Range.IsSatisfiedBy(ComponentVersion.Parse("17.0.0")));
        Assert.Equal(ComponentCondition.ManagedDatabase, requirement.Condition);
        Assert.True(requirement.Detect!.ContainsKey("linux"));
        Assert.Equal("bin/pg_ctl", requirement.HealthCheck!.Path);
    }

    [Fact]
    public void A_conditionless_requirement_is_always_applicable()
    {
        const string json = """
        {
          "schemaVersion": 2,
          "requirements": [
            { "id": "tool", "kind": "tool", "range": ">=1", "required": true }
          ]
        }
        """;

        var manifest = RequirementsManifest.Parse(json);

        var requirement = Assert.Single(manifest.Requirements);
        Assert.Equal(ComponentCondition.Always, requirement.Condition);
        Assert.True(requirement.AppliesTo(managedDatabaseSelected: false));
        Assert.True(requirement.AppliesTo(managedDatabaseSelected: true));
    }

    [Fact]
    public void A_managed_database_requirement_applies_only_in_managed_mode()
    {
        var manifest = RequirementsManifest.Create(
            new ComponentRequirement(
                ComponentId.Parse("postgresql"),
                ComponentKind.Service,
                VersionRange.Parse(">=17.0 <18"),
                Required: true,
                Description: "The project database.",
                Condition: ComponentCondition.ManagedDatabase));

        Assert.Empty(manifest.Applicable(managedDatabaseSelected: false));
        var applicable = Assert.Single(manifest.Applicable(managedDatabaseSelected: true));
        Assert.Equal("postgresql", applicable.Id.Value);
    }

    [Fact]
    public void Parse_roundtrips_through_json()
    {
        var manifest = RequirementsManifest.Create(
            new ComponentRequirement(
                ComponentId.Parse("postgresql"),
                ComponentKind.Service,
                VersionRange.Parse(">=16.4 <18"),
                Required: true,
                Description: "The project database.",
                Condition: ComponentCondition.ManagedDatabase,
                Detect: new Dictionary<string, DetectRule>(StringComparer.Ordinal)
                {
                    ["linux"] = new DetectRule("postgres", ["/usr/lib/postgresql/17/bin"], ["--version"], @"postgres \(PostgreSQL\) (\d+\.\d+)"),
                },
                HealthCheck: new HealthCheck("bin/pg_ctl", ["--version"])));

        var reparsed = RequirementsManifest.Parse(manifest.ToJson());

        Assert.Equal(manifest.Requirements[0].Id, reparsed.Requirements[0].Id);
        Assert.Equal(manifest.Requirements[0].Range, reparsed.Requirements[0].Range);
        Assert.Equal(ComponentCondition.ManagedDatabase, reparsed.Requirements[0].Condition);
        Assert.True(reparsed.Requirements[0].Detect!.ContainsKey("linux"));
        Assert.Equal("bin/pg_ctl", reparsed.Requirements[0].HealthCheck!.Path);
    }

    [Theory]
    [InlineData("""{"schemaVersion": 3, "requirements": []}""", "schema version")]
    [InlineData("""{"schemaVersion": 2, "requirements": []}""", "declares no requirements")]
    [InlineData("""{"schemaVersion": 2, "requirements": [{"id": "Postgres", "kind": "service", "range": ">=1"}]}""", "invalid")]
    [InlineData("""{"schemaVersion": 2, "requirements": [{"id": "postgres", "kind": "spaceship", "range": ">=1"}]}""", "unknown kind")]
    [InlineData("""{"schemaVersion": 2, "requirements": [{"id": "postgres", "kind": "service", "range": "banana"}]}""", "invalid range")]
    [InlineData("""{"schemaVersion": 2, "requirements": [{"id": "postgres", "kind": "service", "range": ">=1", "condition": "sometimes"}]}""", "unknown condition")]
    [InlineData("""{"schemaVersion": 2, "requirements": [{"id": "postgres", "kind": "service", "range": ">=1", "detect": {"amiga": {"executableName": "postgres", "versionArguments": ["--version"], "versionPattern": "x"}}}]}""", "unknown OS")]
    [InlineData("""{"schemaVersion": 2, "requirements": [{"id": "postgres", "kind": "service", "range": ">=1", "healthCheck": {"path": "", "arguments": []}}]}""", "malformed health check")]
    public void Parse_rejects_invalid_manifests(string json, string expectedFragment)
    {
        var exception = Assert.Throws<InvalidManifestException>(() => RequirementsManifest.Parse(json));
        Assert.Contains(expectedFragment, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parse_rejects_duplicate_requirements()
    {
        const string json = """
        {
          "schemaVersion": 2,
          "requirements": [
            { "id": "postgres", "kind": "service", "range": ">=1" },
            { "id": "postgres", "kind": "service", "range": ">=2" }
          ]
        }
        """;

        Assert.Throws<InvalidManifestException>(() => RequirementsManifest.Parse(json));
    }
}

public class ComponentCatalogTests
{
    private static string ValidCatalogJson(string sha256, long size = 100)
    {
        return $$"""
        {
          "schemaVersion": 1,
          "components": [
            {
              "id": "postgresql",
              "kind": "service",
              "description": "Database engine",
              "versions": [
                {
                  "version": "17.5.0",
                  "licence": "PostgreSQL Licence",
                  "artefacts": [
                    {
                      "runtimeId": "linux-x64",
                      "url": "https://downloads.example/postgresql-17.5.0-linux-x64.tar.gz",
                      "mirrors": ["https://mirror.example/postgresql-17.5.0-linux-x64.tar.gz"],
                      "sha256": "{{sha256}}",
                      "size": {{size}},
                      "archiveType": "tar.gz",
                      "entryPoint": "bin/postgres"
                    }
                  ],
                  "detect": {
                    "linux": {
                      "executableName": "postgres",
                      "pathCandidates": ["/usr/lib/postgresql/17/bin"],
                      "versionArguments": ["--version"],
                      "versionPattern": "postgres \\(PostgreSQL\\) (\\d+\\.\\d+\\.\\d+)"
                    }
                  },
                  "healthCheck": { "path": "bin/pg_ctl", "arguments": ["status"] }
                }
              ]
            }
          ]
        }
        """;
    }

    [Fact]
    public void Parse_reads_a_valid_catalog()
    {
        var sha = new string('a', 64);
        var catalog = ComponentCatalog.Parse(ValidCatalogJson(sha));

        var entry = catalog.Find(ComponentId.Parse("postgresql"));
        Assert.NotNull(entry);
        var version = Assert.Single(entry!.Versions);
        Assert.Equal(ComponentVersion.Parse("17.5.0"), version.Version);
        var artefact = Assert.Single(version.Artefacts);
        Assert.Equal("linux-x64", artefact.RuntimeId);
        Assert.Equal(2, artefact.AllUrls().Count());
        Assert.Equal(ArchiveType.TarGz, artefact.ArchiveType);
        Assert.True(version.Detect.ContainsKey("linux"));
        Assert.NotNull(version.HealthCheck);
    }

    [Fact]
    public void Parse_sorts_versions_highest_first()
    {
        var sha = new string('a', 64);
        var twoVersions = $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [
              { "version": "16.4.0", "artefacts": [ { "runtimeId": "linux-x64", "url": "https://x/y", "sha256": "{{sha}}", "size": 10, "archiveType": "raw", "entryPoint": "postgres" } ] },
              { "version": "17.5.0", "artefacts": [ { "runtimeId": "linux-x64", "url": "https://x/y", "sha256": "{{sha}}", "size": 10, "archiveType": "raw", "entryPoint": "postgres" } ] }
            ]
          }]
        }
        """;

        var catalog = ComponentCatalog.Parse(twoVersions);

        Assert.Equal(
            ComponentVersion.Parse("17.5.0"),
            catalog.Entries[0].Versions[0].Version);
    }

    [Fact]
    public void Parse_rejects_a_wrong_length_hash()
    {
        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(ValidCatalogJson("abc123")));
    }

    [Fact]
    public void Parse_rejects_a_non_hex_hash()
    {
        var sha = new string('z', 64);
        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(ValidCatalogJson(sha)));
    }

    [Fact]
    public void Parse_rejects_a_non_http_url()
    {
        var sha = new string('a', 64);
        var json = ValidCatalogJson(sha).Replace("https://downloads.example", "file://downloads.example");
        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(json));
    }

    [Fact]
    public void Parse_rejects_a_component_listed_twice()
    {
        var doubled = $$"""
        {
          "schemaVersion": 1,
          "components": [
            { "id": "postgresql", "kind": "service", "versions": [ { "version": "17.5.0", "artefacts": [ { "runtimeId": "linux-x64", "url": "https://x/a", "sha256": "{{new string('a', 64)}}", "size": 10, "archiveType": "raw", "entryPoint": "postgres" } ] } ] },
            { "id": "postgresql", "kind": "service", "versions": [ { "version": "17.6.0", "artefacts": [ { "runtimeId": "linux-x64", "url": "https://x/b", "sha256": "{{new string('b', 64)}}", "size": 10, "archiveType": "raw", "entryPoint": "postgres" } ] } ] }
          ]
        }
        """;

        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(doubled));
    }

    [Fact]
    public void Parse_rejects_an_unknown_schema_version()
    {
        var sha = new string('a', 64);
        var json = ValidCatalogJson(sha).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 9");
        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(json));
    }

    [Fact]
    public void Parse_rejects_a_duplicate_runtime_id()
    {
        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(InvalidDuplicateRidJson()));
    }

    private static string InvalidDuplicateRidJson()
    {
        var sha = new string('a', 64);
        return $$"""
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [
                { "runtimeId": "linux-x64", "url": "https://x/a", "sha256": "{{sha}}", "size": 10, "archiveType": "raw", "entryPoint": "postgres" },
                { "runtimeId": "linux-x64", "url": "https://x/b", "sha256": "{{sha}}", "size": 10, "archiveType": "raw", "entryPoint": "postgres" }
              ]
            }]
          }]
        }
        """;
    }

    [Fact]
    public void Parse_rejects_an_invalid_version_pattern()
    {
        var invalidPatternJson = """
        {
          "schemaVersion": 1,
          "components": [{
            "id": "postgresql",
            "kind": "service",
            "versions": [{
              "version": "17.5.0",
              "artefacts": [ { "runtimeId": "linux-x64", "url": "https://x/a", "sha256": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "size": 10, "archiveType": "raw", "entryPoint": "postgres" } ],
              "detect": {
                "linux": {
                  "executableName": "postgres",
                  "pathCandidates": [],
                  "versionArguments": ["--version"],
                  "versionPattern": "(((["
                }
              }
            }]
          }]
        }
        """;

        Assert.Throws<InvalidCatalogException>(() => ComponentCatalog.Parse(invalidPatternJson));
    }

    [Fact]
    public void SignedCatalog_refuses_an_unverified_document()
    {
        var sha = new string('a', 64);
        var document = System.Text.Encoding.UTF8.GetBytes(ValidCatalogJson(sha));

        var verifier = new AlwaysFailingVerifier();
        var exception = Assert.Throws<InvalidCatalogException>(
            () => SignedCatalog.Load(document, new byte[64], verifier));

        Assert.Contains("signature", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SignedCatalog_loads_a_verified_document()
    {
        var sha = new string('a', 64);
        var document = System.Text.Encoding.UTF8.GetBytes(ValidCatalogJson(sha));

        var catalog = SignedCatalog.Load(document, new byte[64], new AlwaysPassingVerifier());

        Assert.NotNull(catalog.Find(ComponentId.Parse("postgresql")));
    }

    [Fact]
    public void A_service_requirement_without_an_upper_bound_is_rejected()
    {
        // A service component keeps data on disk that only opens with the
        // major that created it; an open-ended range would let a newer
        // major silently take over. This must be a manifest error at
        // build time, not a surprise on a user machine.
        var exception = Assert.Throws<InvalidManifestException>(
            () => RequirementsManifest.Create(
                new ComponentRequirement(
                    ComponentId.Parse("postgresql"),
                    ComponentKind.Service,
                    VersionRange.Parse(">=16.4"),
                    Required: true,
                    Description: "The project database.")));

        Assert.Contains("no upper bound", exception.Message, StringComparison.Ordinal);
        Assert.Contains("Pin the major", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_rejects_a_service_requirement_without_an_upper_bound()
    {
        var exception = Assert.Throws<InvalidManifestException>(
            () => RequirementsManifest.Parse(
                """
                {
                  "schemaVersion": 2,
                  "requirements": [{
                    "id": "postgresql",
                    "kind": "service",
                    "range": ">=17.0",
                    "required": true
                  }]
                }
                """));

        Assert.Contains("no upper bound", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_stateless_component_may_keep_an_open_range()
    {
        var manifest = RequirementsManifest.Create(
            new ComponentRequirement(
                ComponentId.Parse("dotnet-runtime"),
                ComponentKind.Runtime,
                VersionRange.Parse(">=10.0"),
                Required: true,
                Description: "The .NET runtime."));

        Assert.Single(manifest.Requirements);
    }

    private sealed class AlwaysPassingVerifier : ICatalogVerifier
    {
        public bool Verify(ReadOnlySpan<byte> document, ReadOnlySpan<byte> signature)
        {
            return true;
        }
    }

    private sealed class AlwaysFailingVerifier : ICatalogVerifier
    {
        public bool Verify(ReadOnlySpan<byte> document, ReadOnlySpan<byte> signature)
        {
            return false;
        }
    }
}
