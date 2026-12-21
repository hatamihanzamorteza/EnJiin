using GameStudio.Application;

namespace GameStudio.UI.Tests;

/// <summary>
/// In-memory secret store: records saved values per key.
/// </summary>
internal sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _values = [];

    /// <summary>Gets the saved keys in order, for assertions.</summary>
    public List<string> SavedKeys { get; } = [];

    /// <inheritdoc />
    public Task SaveAsync(string key, string value)
    {
        _values[key] = value;
        SavedKeys.Add(key);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<string?> LoadAsync(string key)
    {
        return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
    }

    /// <inheritdoc />
    public Task DeleteAsync(string key)
    {
        _values.Remove(key);
        return Task.CompletedTask;
    }
}
