using System.Formats.Tar;
using System.IO.Compression;
using GameStudio.Components.Catalog;

namespace GameStudio.Components.Acquisition;

/// <summary>
/// Extracts downloaded component archives into the staging directory.
/// Every entry name is validated against the destination root before a
/// single file is written: entries that escape the destination (dot-dot
/// segments, absolute paths, Windows drive letters), and link or device
/// entries, are rejected loudly instead of being written somewhere
/// unexpected.
/// </summary>
public static class ArchiveExtractor
{
    /// <summary>
    /// Extracts an archive file into a directory that must already exist
    /// and be empty.
    /// </summary>
    /// <param name="archivePath">The downloaded archive.</param>
    /// <param name="archiveType">The archive format.</param>
    /// <param name="destinationRoot">The extraction destination.</param>
    /// <exception cref="InvalidOperationException">The archive contains an unsafe entry.</exception>
    /// <exception cref="IOException">Reading the archive or writing an entry failed.</exception>
    public static void Extract(string archivePath, ArchiveType archiveType, string destinationRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archivePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationRoot);

        switch (archiveType)
        {
            case ArchiveType.Zip:
                ExtractZip(archivePath, destinationRoot);
                break;
            case ArchiveType.TarGz:
                ExtractTarGz(archivePath, destinationRoot);
                break;
            case ArchiveType.Raw:
                // Raw artefacts are stored verbatim; the acquirer renames
                // them to the entry point.
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(archiveType), archiveType, null);
        }
    }

    private static void ExtractZip(string archivePath, string destinationRoot)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            var destination = GetSafeEntryPath(destinationRoot, entry.FullName);
            if (entry.Length == 0 && (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            entry.ExtractToFile(destination, overwrite: true);

            RestoreExecutableFlag(destination, entry.ExternalAttributes);
        }
    }

    private static void ExtractTarGz(string archivePath, string destinationRoot)
    {
        using var raw = File.OpenRead(archivePath);
        using var gzip = new GZipStream(raw, CompressionMode.Decompress);
        using var tar = new TarReader(gzip);

        while (tar.GetNextEntry() is { } entry)
        {
            var entryName = entry.Name;
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(GetSafeEntryPath(destinationRoot, entryName));
                    continue;

                case TarEntryType.SymbolicLink:
                case TarEntryType.HardLink:
                case TarEntryType.CharacterDevice:
                case TarEntryType.BlockDevice:
                case TarEntryType.Fifo:
                    throw new InvalidOperationException(
                        $"Archive entry '{entryName}' is a link or device node; component archives may not contain them.");

                case TarEntryType.RegularFile:
                default:
                    var destination = GetSafeEntryPath(destinationRoot, entryName);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    entry.ExtractToFile(destination, overwrite: true);

                    if (((int)entry.Mode & 0b100_0000_0000) != 0)
                    {
                        MarkExecutable(destination);
                    }

                    break;
            }
        }
    }

    /// <summary>
    /// Resolves an entry name inside the destination root and rejects
    /// anything that resolves outside it.
    /// </summary>
    /// <param name="destinationRoot">The root every entry must stay inside.</param>
    /// <param name="entryName">The entry name from the archive.</param>
    /// <returns>The absolute destination path.</returns>
    /// <exception cref="InvalidOperationException">The entry escapes the destination root.</exception>
    public static string GetSafeEntryPath(string destinationRoot, string entryName)
    {
        var normalized = entryName.Replace('\\', '/').TrimStart('/');

        if (normalized.Length == 0)
        {
            throw new InvalidOperationException("The archive contains an entry with an empty name.");
        }

        // Windows drive letters and UNC prefixes inside entry names are
        // outright hostile; on Unix a colon is a legal file name, so only
        // reject it in a position that forms a drive prefix.
        if (normalized.Contains(':', StringComparison.Ordinal) && OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException($"Archive entry '{entryName}' contains a drive separator.");
        }

        if (normalized.Split('/').Any(segment => segment == ".."))
        {
            throw new InvalidOperationException(
                $"Archive entry '{entryName}' resolves outside the extraction directory.");
        }

        var root = Path.GetFullPath(destinationRoot);
        var destination = Path.GetFullPath(Path.Combine(root, normalized));
        var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
            ? root
            : root + Path.DirectorySeparatorChar;

        if (!destination.StartsWith(rootWithSeparator, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Archive entry '{entryName}' resolves outside the extraction directory.");
        }

        return destination;
    }

    private static void RestoreExecutableFlag(string path, int externalAttributes)
    {
        // Zip entries carry the Unix mode in the high 16 bits of the
        // external attributes when created on Unix.
        var unixMode = externalAttributes >> 16;
        if ((unixMode & 0b100_0000_0000) != 0)
        {
            MarkExecutable(path);
        }
    }

    private static void MarkExecutable(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            }
            catch (IOException)
            {
                // A non-fatal mode failure must not abort the install.
            }
        }
    }
}
