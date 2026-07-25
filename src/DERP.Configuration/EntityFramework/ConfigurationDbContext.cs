using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Configuration;

/// <summary>
/// EF Core context for DERP database-backed configuration.
/// </summary>
public sealed class ConfigurationDbContext(DbContextOptions<ConfigurationDbContext> options)
    : DerpDbContext(options)
{
    public DbSet<ConfigurationEntry> ConfigurationEntries => Set<ConfigurationEntry>();

    protected override string? DefaultSchema => ConfigurationDataDefaults.Schema;
}
