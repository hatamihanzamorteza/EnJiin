using System.IO;

namespace GameStudio.UI.Services;

/// <summary>
/// The production storage-location check: creates the directory when
/// missing, proves writability by creating and removing a probe file,
/// and reads the drive's free space.
/// </summary>
public sealed class StorageLocationValidator : IStorageLocationValidator
{
    private const int VeryLongPathThreshold = 240;

    /// <inheritdoc />
    public StorageLocationAssessment Assess(string path, long minimumFreeBytes, string appBaseDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(appBaseDirectory);

        var fullPath = Path.GetFullPath(path);
        var exists = Directory.Exists(fullPath);
        if (!exists)
        {
            Directory.CreateDirectory(fullPath);
        }

        var isWritable = ProbeWritability(fullPath);
        long? freeBytes = null;
        try
        {
            var root = Path.GetPathRoot(fullPath);
            if (root is not null)
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    freeBytes = drive.AvailableFreeSpace;
                }
            }
        }
        catch (ArgumentException)
        {
            // UNC roots and unusual layouts have no DriveInfo; the free
            // space stays unknown, which the assessment treats as
            // sufficient rather than blocking the user.
        }

        return new StorageLocationAssessment(
            fullPath,
            exists,
            isWritable,
            IsInside(fullPath, appBaseDirectory),
            fullPath.StartsWith(@"\\", StringComparison.Ordinal),
            fullPath.Length > VeryLongPathThreshold,
            freeBytes,
            minimumFreeBytes);
    }

    private static bool ProbeWritability(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, "enjiin-write-probe-" + Guid.NewGuid().ToString("N"));
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsInside(string path, string appBaseDirectory)
    {
        var candidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var application = Path.TrimEndingDirectorySeparator(Path.GetFullPath(appBaseDirectory));
        return candidate.StartsWith(application + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || string.Equals(candidate, application, StringComparison.OrdinalIgnoreCase);
    }
}
