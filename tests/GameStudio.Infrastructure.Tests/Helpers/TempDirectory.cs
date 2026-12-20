namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// Creates a random temporary directory that is deleted recursively on
/// dispose; one instance per test that owns files on disk.
/// </summary>
internal sealed class TempDirectory : IDisposable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TempDirectory"/> class.
    /// </summary>
    public TempDirectory()
    {
        FullPath = Path.Combine(Path.GetTempPath(), "gamestudio-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(FullPath);
    }

    /// <summary>Gets the absolute path of the temporary directory.</summary>
    public string FullPath { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(FullPath, recursive: true);
        }
        catch (IOException)
        {
            // Best effort cleanup; the directory lives under the temp root.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
