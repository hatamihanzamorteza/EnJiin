namespace GameStudio.Platform.IO;

/// <summary>
/// Disk space checks that run before large downloads so the app fails
/// early with an actionable message instead of mid-install.
/// </summary>
public static class DiskSpace
{
    /// <summary>
    /// Gets the free space of the volume containing a directory.
    /// </summary>
    /// <param name="directory">Any path on the volume to check.</param>
    /// <returns>The free bytes, or null when the platform cannot determine it.</returns>
    public static long? GetFreeBytes(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        try
        {
            while (!string.IsNullOrEmpty(directory))
            {
                var root = Path.GetPathRoot(directory);
                var drive = new DriveInfo(root!);
                if (drive.IsReady)
                {
                    return drive.AvailableFreeSpace;
                }

                if (root == directory)
                {
                    return null;
                }

                directory = root!;
            }
        }
        catch (ArgumentException)
        {
            // Relative or invalid path.
        }
        catch (IOException)
        {
            // Drive not ready or network share that vanished.
        }

        return null;
    }

    /// <summary>
    /// Checks whether a directory has at least the required free space.
    /// </summary>
    /// <param name="directory">The directory whose volume is checked.</param>
    /// <param name="requiredBytes">The bytes the operation needs.</param>
    /// <returns>True when the space is available or unknowable; false only when the space is definitely missing.</returns>
    public static bool HasFreeSpace(string directory, long requiredBytes)
    {
        var free = GetFreeBytes(directory);
        return free is null || free.Value >= requiredBytes;
    }
}
