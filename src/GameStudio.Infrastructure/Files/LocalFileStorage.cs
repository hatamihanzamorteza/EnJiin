using System.Text;
using GameStudio.Application;

namespace GameStudio.Infrastructure;

/// <summary>
/// The local file system implementation of <see cref="IFileStorage"/>. Every
/// path is normalized with <c>Path.GetFullPath</c> before use so relative
/// inputs resolve deterministically.
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    // Generated markdown must stay byte-stable across platforms, so files are
    // written UTF-8 without a byte order mark.
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <inheritdoc />
    public Task<bool> ExistsAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);

        // File.Exists is a metadata-only check that performs no content IO and
        // completes in microseconds; running it inline avoids the scheduling
        // overhead of Task.Run for a check this cheap.
        return Task.FromResult(File.Exists(Path.GetFullPath(path)));
    }

    /// <inheritdoc />
    public async Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);

        return await File.ReadAllTextAsync(Path.GetFullPath(path), Encoding.UTF8, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task WriteAllTextAsync(string path, string contents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(contents);

        await File.WriteAllTextAsync(Path.GetFullPath(path), contents, Utf8WithoutBom, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task EnsureDirectoryAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);

        // Directory.CreateDirectory only touches directory metadata, never
        // file content, and is idempotent; a synchronous call is correct and
        // avoids misleading async machinery around a metadata operation.
        Directory.CreateDirectory(Path.GetFullPath(path));

        return Task.CompletedTask;
    }
}
