using DERP.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace DERP.Data;

/// <summary>
/// Applies DERP's common audit and concurrency values immediately before EF Core saves changes.
/// </summary>
public sealed class AuditingSaveChangesInterceptor : SaveChangesInterceptor
{
    private readonly TimeProvider timeProvider;
    private readonly ICurrentActor currentActor;

    public AuditingSaveChangesInterceptor(TimeProvider timeProvider, ICurrentActor currentActor)
    {
        this.timeProvider = timeProvider;
        this.currentActor = currentActor;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ApplyAuditValues(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ApplyAuditValues(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void ApplyAuditValues(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var actorId = currentActor.ActorId;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    StampCreated(entry.Entity, now, actorId);
                    StampVersion(entry.Entity, isNewEntity: true);
                    break;

                case EntityState.Modified:
                    StampModified(entry.Entity, now, actorId);
                    StampVersion(entry.Entity, isNewEntity: false);
                    break;

                case EntityState.Deleted when entry.Entity is ISoftDeletableEntity softDeletableEntity:
                    entry.State = EntityState.Modified;
                    StampDeleted(softDeletableEntity, now, actorId);
                    StampModified(entry.Entity, now, actorId);
                    StampVersion(entry.Entity, isNewEntity: false);
                    break;
            }
        }
    }

    private static void StampCreated(object entity, DateTimeOffset now, string? actorId)
    {
        if (entity is not ICreationAuditedEntity creationAuditedEntity)
        {
            return;
        }

        if (creationAuditedEntity.CreatedAt == default)
        {
            creationAuditedEntity.CreatedAt = now;
        }

        creationAuditedEntity.CreatedBy ??= actorId;
    }

    private static void StampModified(object entity, DateTimeOffset now, string? actorId)
    {
        if (entity is not IModificationAuditedEntity modificationAuditedEntity)
        {
            return;
        }

        modificationAuditedEntity.ModifiedAt = now;
        modificationAuditedEntity.ModifiedBy = actorId;
    }

    private static void StampDeleted(ISoftDeletableEntity entity, DateTimeOffset now, string? actorId)
    {
        entity.IsDeleted = true;
        entity.DeletedAt ??= now;
        entity.DeletedBy ??= actorId;
    }

    private static void StampVersion(object entity, bool isNewEntity)
    {
        if (entity is not IConcurrencyTrackedEntity concurrencyTrackedEntity)
        {
            return;
        }

        if (isNewEntity && concurrencyTrackedEntity.Version != Guid.Empty)
        {
            return;
        }

        concurrencyTrackedEntity.Version = Guid.NewGuid();
    }
}
