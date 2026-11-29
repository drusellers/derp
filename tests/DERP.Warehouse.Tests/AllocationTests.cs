using Microsoft.EntityFrameworkCore;

namespace DERP.Warehouse.Tests;

public sealed class AllocationTests
{
    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(0.00001)]
    public void Invalid_quantities_are_rejected(decimal quantity) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => AllocationPolicy.RequireQuantity(quantity));

    [Test]
    public void Grants_must_fit_both_unshipped_demand_and_unallocated_bin_stock()
    {
        Assert.Multiple(() =>
        {
            Assert.That(AllocationPolicy.CanGrant(6, 10, 0, 10, 0), Is.True);
            Assert.That(AllocationPolicy.CanGrant(6, 10, 5, 10, 0), Is.False);
            Assert.That(AllocationPolicy.CanGrant(6, 10, 0, 10, 5), Is.False);
            Assert.That(AllocationPolicy.CanGrant(4, 10, 6, 10, 6), Is.True);
        });
    }

    [Test]
    public void Ordinary_EF_cannot_insert_or_change_allocation_history()
    {
        using var db = new WarehouseDbContext(new DbContextOptionsBuilder<WarehouseDbContext>()
            .UseNpgsql("Host=localhost;Database=not_contacted").Options);
        var grant = new AllocationGrant(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "{}");
        db.Add(grant);
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        db.Entry(grant).State = EntityState.Unchanged;
        db.Entry(grant).Property(g => g.Quantity).CurrentValue = 2;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
        db.ChangeTracker.Clear();
        db.Attach(grant); db.Remove(grant);
        Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }
}
