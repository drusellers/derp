using DERP.Data;
using Microsoft.EntityFrameworkCore;

namespace DERP.Inventory;

public sealed class InventoryDbContext(DbContextOptions<InventoryDbContext> options) : DerpDbContext(options)
{
    public const string Schema = "inventory";
    protected override string? DefaultSchema => Schema;
    public DbSet<Item> Items => Set<Item>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<long>("item_number_seq", Schema).StartsAt(1);
    }
}
