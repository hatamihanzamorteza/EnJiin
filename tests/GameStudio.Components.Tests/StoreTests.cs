using GameStudio.Components.Model;
using GameStudio.Components.Store;
using Xunit;

namespace GameStudio.Components.Tests;

public class ManagedComponentStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "enjiin-store-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void Register_and_Find_roundtrip_a_component()
    {
        var store = new ManagedComponentStore(_root);
        var component = new StoredComponent(
            ComponentId.Parse("postgresql"),
            ComponentVersion.Parse("17.5.0"),
            ComponentSource.Acquired,
            "bin/postgres",
            DateTimeOffset.UtcNow);

        store.Register(component);
        var found = store.Find(component.Id, component.Version);

        Assert.NotNull(found);
        Assert.Equal(component.EntryPoint, found!.EntryPoint);
        Assert.Equal(ComponentSource.Acquired, found.Source);
    }

    [Fact]
    public void Register_replaces_an_existing_entry()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        var original = new StoredComponent(id, version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow);

        store.Register(original);
        store.Register(original with { EntryPoint = "bin/postgres17" });

        Assert.Single(store.List());
        Assert.Equal("bin/postgres17", store.Find(id, version)!.EntryPoint);
    }

    [Fact]
    public void IsInstalled_requires_the_directory_to_exist()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        store.Register(new StoredComponent(id, version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));

        Assert.False(store.IsInstalled(id, version));

        Directory.CreateDirectory(store.GetInstallDirectory(id, version));
        Assert.True(store.IsInstalled(id, version));
    }

    [Fact]
    public void A_corrupted_index_is_treated_as_an_empty_store()
    {
        var store = new ManagedComponentStore(_root);
        File.WriteAllText(Path.Combine(_root, "store.json"), "{ this is not json");

        var reloaded = new ManagedComponentStore(_root);

        Assert.Empty(reloaded.List());
    }

    [Fact]
    public void CollectGarbage_keeps_referenced_and_the_two_newest_versions()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        foreach (var versionText in new[] { "16.0.0", "16.4.0", "17.0.0", "17.2.0", "17.5.0" })
        {
            var version = ComponentVersion.Parse(versionText);
            store.Register(new StoredComponent(id, version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
            Directory.CreateDirectory(store.GetInstallDirectory(id, version));
        }

        var referenced = new[] { (id, ComponentVersion.Parse("16.0.0")) };

        var removed = store.CollectGarbage(referenced);

        // 17.5.0 and 17.2.0 stay as the two newest; 17.0.0, 16.4.0 go; the
        // referenced 16.0.0 stays.
        Assert.Equal(2, removed);
        Assert.NotNull(store.Find(id, ComponentVersion.Parse("17.5.0")));
        Assert.NotNull(store.Find(id, ComponentVersion.Parse("17.2.0")));
        Assert.NotNull(store.Find(id, ComponentVersion.Parse("16.0.0")));
        Assert.Null(store.Find(id, ComponentVersion.Parse("16.4.0")));
        Assert.Null(store.Find(id, ComponentVersion.Parse("17.0.0")));
    }

    [Fact]
    public void CollectGarbage_removes_the_install_directories()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        var kept = ComponentVersion.Parse("17.5.0");
        // Three unreferenced versions: the newest two stay, 16.0.0 goes.
        var dropped = ComponentVersion.Parse("16.0.0");

        foreach (var version in new[] { kept, ComponentVersion.Parse("17.4.0"), ComponentVersion.Parse("17.3.0"), dropped })
        {
            store.Register(new StoredComponent(id, version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
            Directory.CreateDirectory(store.GetInstallDirectory(id, version));
        }

        store.CollectGarbage([(id, kept)]);

        Assert.False(Directory.Exists(store.GetInstallDirectory(id, dropped)));
        Assert.True(Directory.Exists(store.GetInstallDirectory(id, ComponentVersion.Parse("17.3.0"))));
    }

    [Fact]
    public void Unregister_deletes_the_entry_and_directory()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        store.Register(new StoredComponent(id, version, ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
        var directory = store.GetInstallDirectory(id, version);
        Directory.CreateDirectory(directory);

        store.Unregister(id, version);

        Assert.Null(store.Find(id, version));
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void CleanStaging_removes_junk_but_keeps_a_partial_download()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        var staging = store.GetStagingDirectory(id, version);
        File.WriteAllText(Path.Combine(staging, "download.part"), "half a download");
        Directory.CreateDirectory(Path.Combine(staging, "extract"));
        File.WriteAllText(Path.Combine(staging, "extract", "junk"), "residue of a killed process");

        store.CleanStaging(id, version);

        Assert.True(File.Exists(Path.Combine(staging, "download.part")),
            "a partial download must survive so the next attempt can resume");
        Assert.False(Directory.Exists(Path.Combine(staging, "extract")));
    }

    [Fact]
    public void CleanStagingFully_removes_the_partial_download_too()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        var version = ComponentVersion.Parse("17.5.0");
        var staging = store.GetStagingDirectory(id, version);
        File.WriteAllText(Path.Combine(staging, "download.part"), "consumed by the install");

        store.CleanStagingFully(id, version);

        Assert.False(Directory.Exists(staging));
    }

    [Fact]
    public void FindAll_orders_versions_newest_first()
    {
        var store = new ManagedComponentStore(_root);
        var id = ComponentId.Parse("postgresql");
        foreach (var versionText in new[] { "16.0.0", "17.5.0", "17.0.0" })
        {
            store.Register(new StoredComponent(
                id, ComponentVersion.Parse(versionText), ComponentSource.Acquired, "bin/postgres", DateTimeOffset.UtcNow));
        }

        var versions = store.FindAll(id);

        Assert.Equal(
            ["17.5.0", "17.0.0", "16.0.0"],
            versions.Select(entry => entry.Version.ToString()).ToArray());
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
