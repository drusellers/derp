using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace DERP.Data;

public static class DerpModelBuilderExtensions
{
    private const string SoftDeleteQueryFilterName = "DerpSoftDelete";

    /// <summary>
    /// Applies provider-neutral conventions shared by DERP modules.
    /// </summary>
    public static ModelBuilder UseDerpDataConventions(this ModelBuilder modelBuilder, string? defaultSchema = null)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        if (!string.IsNullOrWhiteSpace(defaultSchema))
        {
            modelBuilder.HasDefaultSchema(defaultSchema);
        }

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            ApplyEntityConventions(modelBuilder, entityType);
        }

        return modelBuilder;
    }

    private static void ApplyEntityConventions(ModelBuilder modelBuilder, IMutableEntityType entityType)
    {
        ApplyPropertyConventions(entityType);
        ApplySoftDeleteQueryFilter(modelBuilder, entityType);
    }

    private static void ApplyPropertyConventions(IMutableEntityType entityType)
    {
        foreach (var property in entityType.GetProperties())
        {
            ApplyDecimalConvention(property);
            ApplyAuditActorConvention(property);
        }

        if (typeof(IConcurrencyTrackedEntity).IsAssignableFrom(entityType.ClrType))
        {
            var versionProperty = entityType.FindProperty(nameof(IConcurrencyTrackedEntity.Version));
            if (versionProperty is not null)
            {
                versionProperty.IsConcurrencyToken = true;
            }
        }
    }

    private static void ApplyDecimalConvention(IMutableProperty property)
    {
        if (property.ClrType != typeof(decimal) && property.ClrType != typeof(decimal?))
        {
            return;
        }

        if (property.GetPrecision() is null)
        {
            property.SetPrecision(DerpDataDefaults.MoneyPrecision);
        }

        if (property.GetScale() is null)
        {
            property.SetScale(DerpDataDefaults.MoneyScale);
        }
    }

    private static void ApplyAuditActorConvention(IMutableProperty property)
    {
        if (property.ClrType != typeof(string))
        {
            return;
        }

        if (property.Name is not (
            nameof(ICreationAuditedEntity.CreatedBy) or
            nameof(IModificationAuditedEntity.ModifiedBy) or
            nameof(ISoftDeletableEntity.DeletedBy)))
        {
            return;
        }

        if (property.GetMaxLength() is null)
        {
            property.SetMaxLength(DerpDataDefaults.AuditActorMaxLength);
        }
    }

    private static void ApplySoftDeleteQueryFilter(ModelBuilder modelBuilder, IMutableEntityType entityType)
    {
        if (entityType.BaseType is not null || entityType.IsOwned() || entityType.FindPrimaryKey() is null)
        {
            return;
        }

        if (!typeof(ISoftDeletableEntity).IsAssignableFrom(entityType.ClrType))
        {
            return;
        }

        var softDeleteFilter = CreateSoftDeleteFilter(entityType.ClrType);
        modelBuilder.Entity(entityType.ClrType).HasQueryFilter(SoftDeleteQueryFilterName, softDeleteFilter);
    }

    private static LambdaExpression CreateSoftDeleteFilter(Type entityType)
    {
        var parameter = Expression.Parameter(entityType, "entity");
        var isDeletedProperty = Expression.Property(parameter, nameof(ISoftDeletableEntity.IsDeleted));
        var isNotDeleted = Expression.Equal(isDeletedProperty, Expression.Constant(false));

        return Expression.Lambda(isNotDeleted, parameter);
    }
}
