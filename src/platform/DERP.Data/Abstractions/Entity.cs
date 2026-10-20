namespace DERP.Data;

/// <summary>
/// Base entity shape for modules that want DERP's common audit and concurrency conventions.
/// Modules can also implement the individual interfaces directly when inheritance is not desirable.
/// </summary>
/// <typeparam name="TKey">The entity key type.</typeparam>
public abstract class Entity<TKey> : IEntity<TKey>, ICreationAuditedEntity, IModificationAuditedEntity, IConcurrencyTrackedEntity
{
    public TKey Id { get; set; } = default!;

    public DateTimeOffset CreatedAt { get; set; }

    public string? CreatedBy { get; set; }

    public DateTimeOffset? ModifiedAt { get; set; }

    public string? ModifiedBy { get; set; }

    public Guid Version { get; set; } = Guid.NewGuid();
}

/// <summary>
/// Base entity shape for modules that want audit, concurrency, and soft-delete behavior.
/// </summary>
/// <typeparam name="TKey">The entity key type.</typeparam>
public abstract class SoftDeletableEntity<TKey> : Entity<TKey>, ISoftDeletableEntity
{
    public bool IsDeleted { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public string? DeletedBy { get; set; }
}
