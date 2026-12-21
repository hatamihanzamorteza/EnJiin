using GameStudio.Application;
using GameStudio.Platform.Security;

namespace GameStudio.Infrastructure;

/// <summary>
/// Adapts the platform file credential store to the application's
/// <see cref="ISecretStore"/> port. Secrets are stored under
/// <c>&lt;state root&gt;/credentials</c> with user-only permissions.
/// </summary>
public sealed class FileSecretStore : ISecretStore
{
    private readonly FileCredentialStore _store;

    /// <summary>
    /// Initializes the store rooted at the state directory.
    /// </summary>
    /// <param name="stateRoot">The resolved state root.</param>
    public FileSecretStore(string stateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _store = new FileCredentialStore(Path.Combine(stateRoot, "credentials"));
    }

    /// <inheritdoc />
    public Task SaveAsync(string key, string value) => _store.SaveAsync(key, value);

    /// <inheritdoc />
    public Task<string?> LoadAsync(string key) => _store.LoadAsync(key);

    /// <inheritdoc />
    public Task DeleteAsync(string key) => _store.DeleteAsync(key);
}
