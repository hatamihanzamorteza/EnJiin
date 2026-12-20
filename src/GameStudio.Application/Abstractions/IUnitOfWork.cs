namespace GameStudio.Application;

/// <summary>
/// Commits all changes tracked by the current unit of work. Implemented by
/// the Persistence layer, including the audit interceptor that stamps
/// creation and modification state.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>Persists all pending changes.</summary>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The number of affected state entries.</returns>
    Task<int> SaveChangesAsync(CancellationToken cancellationToken);
}
