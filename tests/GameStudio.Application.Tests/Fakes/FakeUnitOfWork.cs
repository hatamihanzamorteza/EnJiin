namespace GameStudio.Application.Tests;

/// <summary>
/// In-memory implementation of <see cref="IUnitOfWork"/> that counts the
/// saves performed through it.
/// </summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    private int _saveCount;

    /// <summary>Gets the number of times changes were saved.</summary>
    public int SaveCount => _saveCount;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        _saveCount++;
        return Task.FromResult(_saveCount);
    }
}
