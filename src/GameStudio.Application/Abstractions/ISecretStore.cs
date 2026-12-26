namespace GameStudio.Application;

/// <summary>
/// Stores small secrets (database passwords, external connection strings)
/// keyed by name. Implementations must keep the values out of plain-text
/// configuration files; the desktop client persists them in the OS-appropriate
/// user-only location.
/// </summary>
public interface ISecretStore
{
    /// <summary>Saves a secret under a key, replacing any previous value.</summary>
    /// <param name="key">The secret key.</param>
    /// <param name="value">The secret value.</param>
    /// <returns>A task that completes when the secret is persisted.</returns>
    Task SaveAsync(string key, string value);

    /// <summary>Reads a secret, returning null when it does not exist.</summary>
    /// <param name="key">The secret key.</param>
    /// <returns>The stored value, or null.</returns>
    Task<string?> LoadAsync(string key);

    /// <summary>Deletes a secret; deleting an absent key is not an error.</summary>
    /// <param name="key">The secret key.</param>
    /// <returns>A task that completes when the secret is deleted.</returns>
    Task DeleteAsync(string key);
}

/// <summary>The well-known secret keys used by the desktop client.</summary>
public static class SecretKeys
{
    /// <summary>The connection string of the external database server (mode B).</summary>
    public const string ExternalDatabase = "database-external-connection";
}
