namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IFileStorage"/> backed by a
/// dictionary; missing reads throw like the real file system would.
/// </summary>
internal sealed class FakeFileStorage : IFileStorage
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _directories = new(StringComparer.Ordinal);

    /// <summary>Gets the paths whose content was read, for assertions.</summary>
    public List<string> ReadPaths { get; } = [];

    /// <summary>Seeds a file with content at the specified absolute path.</summary>
    /// <param name="path">The absolute path of the file.</param>
    /// <param name="contents">The content to store.</param>
    public void SeedFile(string path, string contents)
    {
        _files[path] = contents;
    }

    public Task<bool> ExistsAsync(string path, CancellationToken cancellationToken)
    {
        return Task.FromResult(_files.ContainsKey(path));
    }

    public Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
    {
        ReadPaths.Add(path);

        if (!_files.TryGetValue(path, out string? contents))
        {
            throw new FileNotFoundException($"The file '{path}' was not found.", path);
        }

        return Task.FromResult(contents);
    }

    public Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken)
    {
        _files[path] = contents;
        return Task.CompletedTask;
    }

    public Task EnsureDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        _directories.Add(path);
        return Task.CompletedTask;
    }
}
