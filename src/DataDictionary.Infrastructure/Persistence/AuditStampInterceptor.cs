using DataDictionary.Application.Abstractions;
using DataDictionary.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DataDictionary.Infrastructure.Persistence;

/// <summary>
/// Sets CreatedUtc/ModifiedUtc/CreatedBy/ModifiedBy from the injected clock and caller on every save (plan.md section 3).
/// The field-level audit trail with its integrity chain arrives in P2 and will extend this interceptor.
/// </summary>
public sealed class AuditStampInterceptor(IClock clock, ICurrentUser currentUser) : SaveChangesInterceptor
{
    public const string SystemUser = "system";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = clock.UtcNow.UtcDateTime;
        var user = currentUser.UserId ?? SystemUser;

        foreach (var entry in context.ChangeTracker.Entries<Entity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.StampCreated(now, user);
                    break;
                case EntityState.Modified:
                    entry.Entity.StampModified(now, user);
                    break;
                default:
                    break;
            }
        }
    }
}
