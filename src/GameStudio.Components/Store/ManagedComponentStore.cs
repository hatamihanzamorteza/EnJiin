using System.Text.Json;
using GameStudio.Components.Model;

namespace GameStudio.Components.Store;

/// <summary>
/// How a stored component got into the store.
/// </summary>
public enum ComponentSource
{
    /// <summary>Downloaded from the catalog and installed by the application.</summary>
    Acquired,

    /// <summary>Imported from a local offline bundle (file or directory) without network access.</summary>
    Imported,
}

/// <summary>
/// One installed component in the managed store.
/// </summary>
/// <param name="Id">The component identifier.</param>
/// <param name="Version">The installed version.</param>
/// <param name="Source">How it got into the store.</param>
/// <param name="EntryPoint">The main executable inside the component directory, forward slashes.</param>
/// <param name="InstalledUtc">When the install completed.</param>
public sealed record StoredComponent(
    ComponentId Id,
    ComponentVersion Version,
    ComponentSource Source,
    string EntryPoint,
    DateTimeOffset InstalledUtc);

/// <summary>
/// The managed component store: the layout under the components root
/// (<c>&lt;id&gt;/&lt;version&gt;/</c>), the index file recording every
/// installed component, and the garbage collector. All index writes go
/// through a temporary file and an atomic rename, so a crash during an
/// update can never leave a half-written index.
///
/// The staging directory lives inside the components root on purpose:
/// the final install step renames a staged directory into place, and a
/// rename is only atomic within one file system.
/// </summary>
public sealed class ManagedComponentStore
{
    private const string IndexFileName = "store.json";
    private const string StagingFolderName = "staging";

    private static readonly JsonSerializerOptions SerializerOptions = ComponentJson.Options;

    private readonly string _root;

    /// <summary>
    /// Initializes the store at a components root. The directory is
    /// created when missing.
    /// </summary>
    /// <param name="root">The components root directory.</param>
    public ManagedComponentStore(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        _root = root;
        Directory.CreateDirectory(root);
    }

    /// <summary>Gets the components root directory.</summary>
    public string Root => _root;

    /// <summary>
    /// Lists every installed component.
    /// </summary>
    /// <returns>The stored components.</returns>
    public IReadOnlyList<StoredComponent> List()
    {
        return ReadIndex().Entries;
    }

    /// <summary>
    /// Finds an installed component.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    /// <returns>The stored component, or null when not installed.</returns>
    public StoredComponent? Find(ComponentId id, ComponentVersion version)
    {
        return ReadIndex().Entries.FirstOrDefault(entry => entry.Id == id && entry.Version == version);
    }

    /// <summary>
    /// Lists the installed versions of one component, highest first.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <returns>The stored components for the identifier.</returns>
    public IReadOnlyList<StoredComponent> FindAll(ComponentId id)
    {
        return ReadIndex().Entries
            .Where(entry => entry.Id == id)
            .OrderByDescending(entry => entry.Version)
            .ToList();
    }

    /// <summary>
    /// Checks whether an exact version is installed and present on disk.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    /// <returns>True when the install directory and index entry both exist.</returns>
    public bool IsInstalled(ComponentId id, ComponentVersion version)
    {
        return Find(id, version) is not null && Directory.Exists(GetInstallDirectory(id, version));
    }

    /// <summary>
    /// Gets the install directory of a component version. The directory
    /// itself only exists after a successful install.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    /// <returns>The absolute install directory.</returns>
    public string GetInstallDirectory(ComponentId id, ComponentVersion version)
    {
        return Path.Combine(_root, id.Value, version.ToString()!);
    }

    /// <summary>
    /// Gets the private staging directory for a component version, created
    /// on demand. Same volume as the install directory, so the final
    /// rename is atomic.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    /// <returns>The staging directory.</returns>
    public string GetStagingDirectory(ComponentId id, ComponentVersion version)
    {
        var staging = Path.Combine(_root, StagingFolderName, id.Value, version.ToString()!);
        Directory.CreateDirectory(staging);
        return staging;
    }

    /// <summary>
    /// Removes everything under the staging directory. Called while
    /// holding the install lock, before any download: a leftover staging
    /// tree is always the residue of a killed process, because a completed
    /// install never leaves one behind.
    /// </summary>
    public void CleanStaging()
    {
        var staging = Path.Combine(_root, StagingFolderName);
        if (!Directory.Exists(staging))
        {
            return;
        }

        foreach (var directory in Directory.EnumerateDirectories(staging))
        {
            TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// Removes the staging residue of one component version but keeps a
    /// partial download, so a killed install resumes on the next attempt
    /// instead of starting from zero. Only completed installs leave no
    /// part file behind, and extraction trees are always rebuilt from the
    /// verified archive, so deleting them is always safe.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    public void CleanStaging(ComponentId id, ComponentVersion version)
    {
        var staging = Path.Combine(_root, StagingFolderName, id.Value, version.ToString()!);
        if (!Directory.Exists(staging))
        {
            return;
        }

        var partFile = Path.Combine(staging, "download.part");
        foreach (var directory in Directory.EnumerateDirectories(staging))
        {
            TryDeleteDirectory(directory);
        }

        foreach (var file in Directory.EnumerateFiles(staging))
        {
            if (!string.Equals(Path.GetFileName(file), "download.part", StringComparison.Ordinal))
            {
                TryDeleteFile(file);
            }
        }
    }

    /// <summary>
    /// Gets the directory an artefact extracts into before the atomic
    /// rename, distinct from the download staging directory.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    /// <returns>The extraction staging directory.</returns>
    public string GetExtractionDirectory(ComponentId id, ComponentVersion version)
    {
        return Path.Combine(_root, StagingFolderName, id.Value, version.ToString()!, "extract");
    }

    /// <summary>
    /// Records a completed install in the index.
    /// </summary>
    /// <param name="component">The installed component.</param>
    public void Register(StoredComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);

        var index = ReadIndex();
        var remaining = index.Entries
            .Where(entry => !(entry.Id == component.Id && entry.Version == component.Version))
            .Append(component)
            .OrderBy(entry => entry.Id.Value, StringComparer.Ordinal)
            .ThenByDescending(entry => entry.Version)
            .ToList();

        WriteIndex(new StoreIndex(index.SchemaVersion, remaining));
    }

    /// <summary>
    /// Removes a component version from the index and deletes its install
    /// directory. Unregistering an absent component is not an error.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    public void Unregister(ComponentId id, ComponentVersion version)
    {
        var index = ReadIndex();
        var remaining = index.Entries
            .Where(entry => !(entry.Id == id && entry.Version == version))
            .ToList();

        if (remaining.Count != index.Entries.Count)
        {
            WriteIndex(new StoreIndex(index.SchemaVersion, remaining));
        }

        TryDeleteDirectory(GetInstallDirectory(id, version));
    }

    /// <summary>
    /// Deletes every stored version that is neither referenced by the
    /// current manifest nor among the newest kept versions of its
    /// component. Only managed installs are ever touched; components
    /// discovered on the system are not part of this store.
    /// </summary>
    /// <param name="referenced">The versions the application requires now.</param>
    /// <param name="keepNewest">How many unreferenced versions of each component to keep, defaulting to 2.</param>
    /// <returns>The number of removed versions.</returns>
    public int CollectGarbage(IReadOnlyList<(ComponentId Id, ComponentVersion Version)> referenced, int keepNewest = 2)
    {
        ArgumentNullException.ThrowIfNull(referenced);

        var index = ReadIndex();
        var referencedSet = referenced.ToHashSet();
        var byComponent = index.Entries
            .GroupBy(entry => entry.Id)
            .ToList();

        var kept = new List<StoredComponent>();
        var removed = 0;

        foreach (var group in byComponent)
        {
            var versions = group.OrderByDescending(entry => entry.Version).ToList();
            var unreferencedKept = 0;

            foreach (var entry in versions)
            {
                var isReferenced = referencedSet.Contains((entry.Id, entry.Version));
                if (isReferenced || unreferencedKept < keepNewest)
                {
                    kept.Add(entry);
                    if (!isReferenced)
                    {
                        unreferencedKept++;
                    }
                }
                else
                {
                    TryDeleteDirectory(GetInstallDirectory(entry.Id, entry.Version));
                    removed++;
                }
            }
        }

        if (removed > 0)
        {
            WriteIndex(new StoreIndex(index.SchemaVersion, kept));
        }

        return removed;
    }

    private StoreIndex ReadIndex()
    {
        var path = Path.Combine(_root, IndexFileName);
        if (!File.Exists(path))
        {
            return new StoreIndex(1, []);
        }

        try
        {
            using var stream = File.OpenRead(path);
            var index = JsonSerializer.Deserialize<StoreIndex>(stream, SerializerOptions);
            if (index?.Entries is null)
            {
                return new StoreIndex(1, []);
            }

            return index;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // An unreadable index is treated as an empty store: installs
            // re-register what is on disk, and a corrupted index must not
            // brick the application. The directories are the truth.
            return new StoreIndex(1, []);
        }
    }

    private void WriteIndex(StoreIndex index)
    {
        var path = Path.Combine(_root, IndexFileName);
        var temporary = path + ".tmp";

        var json = JsonSerializer.Serialize(index, SerializerOptions);
        File.WriteAllText(temporary, json);
        File.Move(temporary, path, overwrite: true);
    }

    /// <summary>
    /// Removes the entire staging directory of one component version,
    /// including a partial download. Called after a successful install,
    /// which consumes the part file.
    /// </summary>
    /// <param name="id">The component identifier.</param>
    /// <param name="version">The exact version.</param>
    public void CleanStagingFully(ComponentId id, ComponentVersion version)
    {
        TryDeleteDirectory(Path.Combine(_root, StagingFolderName, id.Value, version.ToString()!));
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (UnauthorizedAccessException)
        {
            // Locked files are left for a later collection run.
        }
        catch (IOException)
        {
            // Same: a locked part file must not abort an install.
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (UnauthorizedAccessException)
        {
            // A locked directory is left for a later collection run.
        }
        catch (IOException)
        {
            // Same: locked files do not abort the garbage collector.
        }
    }

    private sealed record StoreIndex(
        int SchemaVersion,
        List<StoredComponent> Entries);
}
