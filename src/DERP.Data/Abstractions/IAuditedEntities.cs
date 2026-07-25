namespace DERP.Data;

/// <summary>
/// Tracks who created a row and when it was created.
/// </summary>
public interface ICreationAuditedEntity
{
    DateTimeOffset CreatedAt { get; set; }

    string? CreatedBy { get; set; }
}

/// <summary>
/// Tracks who last changed a row and when it changed.
/// </summary>
public interface IModificationAuditedEntity
{
    DateTimeOffset? ModifiedAt { get; set; }

    string? ModifiedBy { get; set; }
}

/// <summary>
/// Marks an entity as soft deletable. DERP data conventions add a default query filter for this shape.
/// </summary>
public interface ISoftDeletableEntity
{
    bool IsDeleted { get; set; }

    DateTimeOffset? DeletedAt { get; set; }

    string? DeletedBy { get; set; }
}

/// <summary>
/// Tracks a provider-neutral optimistic concurrency token.
/// </summary>
public interface IConcurrencyTrackedEntity
{
    Guid Version { get; set; }
}
