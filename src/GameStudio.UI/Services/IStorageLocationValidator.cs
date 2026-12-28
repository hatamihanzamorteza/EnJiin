namespace GameStudio.UI.Services;

/// <summary>
/// The result of checking one candidate storage location: the facts the
/// first-run wizard explains to the user, with nothing hidden.
/// </summary>
/// <param name="Path">The location that was checked.</param>
/// <param name="Exists">Whether the directory exists.</param>
/// <param name="IsWritable">Whether a file could be created and removed in it.</param>
/// <param name="IsInsideAppFolder">Whether the location is inside the application's own install folder, where an update would destroy it.</param>
/// <param name="IsNetworkPath">Whether the location is a UNC path (a network share).</param>
/// <param name="IsVeryLongPath">Whether the path is close to the operating system's length limit.</param>
/// <param name="FreeBytes">The free space on the location's drive, when it can be determined.</param>
/// <param name="MinimumFreeBytes">The free space the location is expected to provide.</param>
public sealed record StorageLocationAssessment(
    string Path,
    bool Exists,
    bool IsWritable,
    bool IsInsideAppFolder,
    bool IsNetworkPath,
    bool IsVeryLongPath,
    long? FreeBytes,
    long MinimumFreeBytes)
{
    /// <summary>
    /// Gets whether the location has at least the expected free space;
    /// unknown free space (some network shares) counts as sufficient.
    /// </summary>
    public bool HasEnoughFreeSpace => FreeBytes is null || FreeBytes >= MinimumFreeBytes;
}

/// <summary>
/// Checks a candidate storage location with real file-system probes. A
/// port so the wizard's validation can be tested without touching the
/// machine.
/// </summary>
public interface IStorageLocationValidator
{
    /// <summary>
    /// Assesses one candidate location.
    /// </summary>
    /// <param name="path">The candidate directory.</param>
    /// <param name="minimumFreeBytes">The free space the location should provide.</param>
    /// <param name="appBaseDirectory">The application's own folder, which storage must not live in.</param>
    /// <returns>The assessment.</returns>
    StorageLocationAssessment Assess(string path, long minimumFreeBytes, string appBaseDirectory);
}
