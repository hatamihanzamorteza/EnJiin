namespace GameStudio.UI.Services;

/// <summary>
/// Reads the free space of a folder, so the components step can show
/// how much room a download has before it starts. A port so the step
/// stays testable: the desktop host supplies the real drive query,
/// tests a fixed number.
/// </summary>
public interface IStorageSpaceInfo
{
    /// <summary>
    /// Gets the free space of the volume containing a directory.
    /// </summary>
    /// <param name="directory">Any path on the volume to check.</param>
    /// <returns>The free bytes, or null when the platform cannot determine it.</returns>
    long? GetFreeBytes(string directory);
}

/// <summary>
/// The production implementation over the platform's drive query.
/// </summary>
public sealed class StorageSpaceInfo : IStorageSpaceInfo
{
    /// <inheritdoc />
    public long? GetFreeBytes(string directory) =>
        GameStudio.Platform.IO.DiskSpace.GetFreeBytes(directory);
}

/// <summary>
/// The no-op used when nobody supplied the port: the note simply shows
/// no free-space figure rather than blocking anything.
/// </summary>
public sealed class NoStorageSpaceInfo : IStorageSpaceInfo
{
    private NoStorageSpaceInfo()
    {
    }

    /// <summary>Gets the shared instance.</summary>
    public static NoStorageSpaceInfo Instance { get; } = new();

    /// <inheritdoc />
    public long? GetFreeBytes(string directory) => null;
}
