using GameStudio.Application;

namespace GameStudio.Infrastructure.Tests;

/// <summary>
/// In-memory secret store for provisioner and service tests.
/// </summary>
internal sealed class InMemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task SaveAsync(string key, string value)
    {
        _values[key] = value;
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
