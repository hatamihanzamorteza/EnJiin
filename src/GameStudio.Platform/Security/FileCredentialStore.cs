using System.Text;
using System.Text.Json;

namespace GameStudio.Platform.Security;

/// <summary>
/// Stores small secrets (database passwords, connection strings) keyed by
/// name. Implementations must keep the values out of plain-text
/// configuration files.
/// </summary>
public interface ICredentialStore
{
    /// <summary>Saves a secret under a key, replacing any previous value.</summary>
    /// <param name="key">The credential key; file-system-safe.</param>
    /// <param name="value">The secret to store.</param>
    /// <returns>A task that completes when the secret is persisted.</returns>
    Task SaveAsync(string key, string value);

    /// <summary>Reads a secret, returning null when it does not exist.</summary>
    /// <param name="key">The credential key.</param>
    /// <returns>The stored secret, or null.</returns>
    Task<string?> LoadAsync(string key);

    /// <summary>Deletes a secret; deleting an absent key is not an error.</summary>
    /// <param name="key">The credential key.</param>
    /// <returns>A task that completes when the secret is deleted.</returns>
    Task DeleteAsync(string key);
}

/// <summary>
/// A file-backed credential store. Secrets live under the state root in
/// one file per key, restricted to the current user: on POSIX systems the
/// file mode is 600, on Windows the per-user profile already isolates
/// <c>%LOCALAPPDATA%</c>. It is a deliberate fallback for machines without
/// a usable OS keychain integration; see ADR 0006 for the full trade-off
/// and the upgrade path (Windows DPAPI, macOS Keychain, libsecret).
/// </summary>
public sealed class FileCredentialStore : ICredentialStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

    private readonly string _directory;

    /// <summary>Initializes the store rooted at a directory.</summary>
    /// <param name="directory">The directory holding one secret file per key.</param>
    public FileCredentialStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    /// <inheritdoc />
    public Task SaveAsync(string key, string value)
    {
        ValidateKey(key);
        ArgumentNullException.ThrowIfNull(value);

        var (path, temporaryPath) = GetPaths(key);
        Directory.CreateDirectory(_directory);

        using (var stream = File.Create(temporaryPath))
        {
            JsonSerializer.Serialize(stream, new StoredCredential(value), SerializerOptions);
        }

        ApplyUserOnlyPermissions(temporaryPath);
        File.Move(temporaryPath, path, overwrite: true);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<string?> LoadAsync(string key)
    {
        ValidateKey(key);

        var (path, _) = GetPaths(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var credential = await JsonSerializer.DeserializeAsync<StoredCredential>(stream);
            return credential?.Value;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public Task DeleteAsync(string key)
    {
        ValidateKey(key);

        var (path, _) = GetPaths(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private (string Path, string TemporaryPath) GetPaths(string key)
    {
        var path = Path.Combine(_directory, $"{key}.json");
        return (path, path + ".tmp");
    }

    private static void ValidateKey(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException(
                $"Credential key '{key}' contains characters that are not file-system-safe.",
                nameof(key));
        }
    }

    private static void ApplyUserOnlyPermissions(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            // POSIX: chmod 600 (read/write for the owner only).
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        // Windows: the file inherits the per-user ACL of %LOCALAPPDATA%;
        // no broadening permissions is needed.
    }

    private sealed record StoredCredential(string Value);
}
