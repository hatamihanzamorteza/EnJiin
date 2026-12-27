using GameStudio.Components.Manifest;
using GameStudio.Components.Model;
using GameStudio.Desktop.Startup;
using Xunit;

namespace GameStudio.Desktop.Tests;

/// <summary>
/// The manifest that actually ships in the build. The stateful-range
/// rule is enforced at parse time, so a manifest that breaks the
/// database's major-version safety cannot be built at all: this test
/// loads the very resource the application embeds and fails the build
/// if it stops satisfying the rules.
/// </summary>
public sealed class ShippedManifestTests
{
    [Fact]
    public void The_embedded_manifest_parses()
    {
        var manifest = LoadEmbeddedManifest();

        Assert.NotEmpty(manifest.Requirements);
        Assert.Equal(RequirementsManifest.CurrentSchemaVersion, manifest.SchemaVersion);
    }

    [Fact]
    public void The_shipped_postgresql_requirement_pins_its_major()
    {
        var manifest = LoadEmbeddedManifest();

        var requirement = manifest.Find(ComponentId.Parse("postgresql"));
        Assert.NotNull(requirement);
        Assert.Equal(ComponentKind.Service, requirement!.Kind);

        // A service component must pin its major with an upper bound:
        // the catalog ships 17.x, so the range covers 17 and no other
        // major, and a PostgreSQL 18 appearing on a machine can never
        // take over an existing 17 cluster.
        Assert.NotNull(requirement.Range.Maximum);
        Assert.True(requirement.Range.IsSatisfiedBy(ComponentVersion.Parse("17.12.0")));
        Assert.True(requirement.Range.IsSatisfiedBy(ComponentVersion.Parse("17.0.0")));
        Assert.False(requirement.Range.IsSatisfiedBy(ComponentVersion.Parse("16.4.0")));
        Assert.False(requirement.Range.IsSatisfiedBy(ComponentVersion.Parse("18.0.0")));
        Assert.False(requirement.Range.IsSatisfiedBy(ComponentVersion.Parse("18.0.0-rc.1")));
    }

    [Fact]
    public void The_embedded_range_matches_what_new_clusters_are_pinned_to()
    {
        // The provisioner validates brand-new clusters against exactly
        // this range; the two must never drift apart.
        var manifest = LoadEmbeddedManifest();
        var requirement = manifest.Find(ComponentId.Parse("postgresql"));

        Assert.Equal(requirement!.Range, ComponentServiceBuilder.EmbeddedDatabaseRange());
    }

    private static RequirementsManifest LoadEmbeddedManifest()
    {
        var assembly = typeof(ReconcileComponentsStep).Assembly;
        var resourceName = assembly.GetManifestResourceNames()
            .First(name => name.EndsWith("components.manifest.json", StringComparison.Ordinal));

        using var stream = assembly.GetManifestResourceStream(resourceName)!;
        using var reader = new StreamReader(stream);
        return RequirementsManifest.Parse(reader.ReadToEnd());
    }
}
