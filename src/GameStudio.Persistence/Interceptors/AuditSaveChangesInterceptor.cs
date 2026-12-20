using GameStudio.Application;
using GameStudio.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GameStudio.Persistence;

/// <summary>
/// Stamps creation and modification audit state on every saved
/// <see cref="IAuditableEntity"/> from the acting user and the clock.
/// </summary>
/// <remarks>
/// The domain already stamps audit state through its factory and mutation
/// methods; the interceptor fills the gaps (entities arriving without audit
/// state) and refreshes the modification stamp on every save, so the two
/// paths stay consistent.
/// </remarks>
public sealed class AuditSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUserContext _currentUser;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the
    /// <see cref="AuditSaveChangesInterceptor"/> class.
    /// </summary>
    /// <param name="currentUser">The user the save is attributed to.</param>
    /// <param name="clock">The clock the save is stamped with.</param>
    public AuditSaveChangesInterceptor(ICurrentUserContext currentUser, IClock clock)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        if (eventData.Context is not null)
        {
            StampAuditFields(eventData.Context);
        }

        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            StampAuditFields(eventData.Context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void StampAuditFields(DbContext context)
    {
        // One timestamp and one actor per save keep all entries of a unit of
        // work consistent.
        DateTimeOffset utcNow = _clock.UtcNow;
        string actor = _currentUser.DisplayName;

        foreach (EntityEntry entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is not IAuditableEntity entity)
            {
                continue;
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    if (entity.CreatedUtc == default)
                    {
                        entry.Property(nameof(IAuditableEntity.CreatedUtc)).CurrentValue = utcNow;
                    }

                    if (string.IsNullOrWhiteSpace(entity.CreatedBy))
                    {
                        entry.Property(nameof(IAuditableEntity.CreatedBy)).CurrentValue = actor;
                    }

                    entry.Property(nameof(IAuditableEntity.ModifiedUtc)).CurrentValue = utcNow;
                    entry.Property(nameof(IAuditableEntity.ModifiedBy)).CurrentValue = actor;
                    break;

                case EntityState.Modified:
                case EntityState.Deleted:
                    entry.Property(nameof(IAuditableEntity.ModifiedUtc)).CurrentValue = utcNow;
                    entry.Property(nameof(IAuditableEntity.ModifiedBy)).CurrentValue = actor;
                    break;
            }
        }
    }
}
