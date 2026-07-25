using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.IAM;

/// <summary>
/// EF Core context for Identity and Access Management data.
/// </summary>
public sealed class IamDbContext : DerpDbContext
{
    public IamDbContext(DbContextOptions<IamDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<Identity> Identities => Set<Identity>();

    protected override string? DefaultSchema => IamDataDefaults.Schema;
}
