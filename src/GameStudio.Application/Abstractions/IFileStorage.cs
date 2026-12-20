namespace GameStudio.Application;

/// <summary>
/// Abstracts text file access inside the generated workspaces so the
/// application layer stays free of file system concerns. Implemented by the
/// Infrastructure layer against the local file system.
/// </summary>
public interface IFileStorage
{
    /// <summary>Determines whether a file exists at the specified path.</summary>
    /// <param name="path">The absolute path to check.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>True when the file exists.</returns>
    Task<bool> ExistsAsync(string path, CancellationToken cancellationToken);

    /// <summary>Reads the text content of the file at the specified path.</summary>
    /// <param name="path">The absolute path to read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The text content of the file.</returns>
    Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken);

    /// <summary>Writes the text content to the file at the specified path, replacing any existing content.</summary>
    /// <param name="path">The absolute path to write.</param>
    /// <param name="contents">The text content to write.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken);

    /// <summary>Ensures the directory at the specified path exists, creating it when necessary.</summary>
    /// <param name="path">The absolute directory path to ensure.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    Task EnsureDirectoryAsync(string path, CancellationToken cancellationToken);
}
