using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace DERP.Data;

/// <summary>
/// Base EF Core context for DERP modules.
/// </summary>
public abstract class DerpDbContext : DbContext
{
    protected DerpDbContext(DbContextOptions options)
        : base(options)
    {
    }

    /// <summary>
    /// Optional default schema for all entities in this context.
    /// </summary>
    protected virtual string? DefaultSchema => null;

    /// <summary>
    /// Assemblies whose IEntityTypeConfiguration implementations should be applied automatically.
    /// Defaults to the concrete context's assembly.
    /// </summary>
    protected virtual IEnumerable<Assembly> ModelConfigurationAssemblies => [GetType().Assembly];

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(DerpCommandInterceptor.Instance);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ParadeDB adds this at model initialization. Database-wide extensions belong
        // to the early System migrations, not to every module's migration/snapshot.
        modelBuilder.Model.RemoveAnnotation("Npgsql:PostgresExtension:pg_search");

        foreach (var assembly in ModelConfigurationAssemblies.Distinct())
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }

        ConfigureModel(modelBuilder);
        modelBuilder.UseDerpDataConventions(DefaultSchema);
    }

    /// <summary>
    /// Lets a module add model configuration without replacing DERP's shared conventions.
    /// </summary>
    protected virtual void ConfigureModel(ModelBuilder modelBuilder)
    {
    }
}
