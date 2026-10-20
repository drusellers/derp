namespace DERP.Data;

/// <summary>
/// Identifies an EF Core entity by its primary key value.
/// </summary>
/// <typeparam name="TKey">The entity key type.</typeparam>
public interface IEntity<TKey>
{
    TKey Id { get; set; }
}
