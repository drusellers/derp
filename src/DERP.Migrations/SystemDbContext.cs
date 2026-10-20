using Microsoft.EntityFrameworkCore;

namespace DERP.Migrations;

/// <summary>Database-wide bootstrap migrations, applied before any module. Owns no business tables.</summary>
public sealed class SystemDbContext(DbContextOptions<SystemDbContext> options) : DbContext(options)
{
    public const string Schema = "system";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.HasPostgresExtension("pg_search");
    }
}
