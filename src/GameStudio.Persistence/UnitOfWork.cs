using GameStudio.Application;
using Microsoft.EntityFrameworkCore;

namespace GameStudio.Persistence;

/// <summary>
/// The EF Core implementation of <see cref="IUnitOfWork"/>: commits the
/// tracked changes of the scoped <see cref="GameStudioDbContext"/>, including
/// the audit stamping performed by <see cref="AuditSaveChangesInterceptor"/>.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly GameStudioDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="UnitOfWork"/> class.
    /// </summary>
    /// <param name="context">The database context whose changes are committed.</param>
    public UnitOfWork(GameStudioDbContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    /// <inheritdoc />
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        return _context.SaveChangesAsync(cancellationToken);
    }
}
