using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Purchasing.Tests;

public sealed class PurchaseOrderTests
{
    [Test]
    public void Header_and_lines_capture_stable_references_and_agreed_costs()
    {
        var vendorId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var date = new DateOnly(2026, 10, 20);
        var order = new PurchaseOrder(vendorId, date);
        var first = order.AddLine(itemId, 2.5m, 12.3456m, "VENDOR-SKU");
        var second = order.AddLine(itemId, 1m, 0m);
        Assert.Multiple(() =>
        {
            Assert.That(order.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(order.Number, Is.Empty);
            Assert.That(order.VendorId, Is.EqualTo(vendorId));
            Assert.That(order.OrderDate, Is.EqualTo(date));
            Assert.That(order.Lines, Has.Count.EqualTo(2));
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
            Assert.That(first.PurchaseOrderId, Is.EqualTo(order.Id));
            Assert.That(first.ItemId, Is.EqualTo(itemId));
            Assert.That(first.LineNumber, Is.EqualTo(1));
            Assert.That(second.LineNumber, Is.EqualTo(2));
            Assert.That(first.Quantity, Is.EqualTo(2.5m));
            Assert.That(first.UnitCost, Is.EqualTo(12.3456m));
            Assert.That(first.VendorItemNumber, Is.EqualTo("VENDOR-SKU"));
        });
    }

    [Test]
    public void Supplier_model_has_flat_price_required_SKU_and_partial_preference_constraint()
    {
        using var db = new PurchasingDbContext(new DbContextOptionsBuilder<PurchasingDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=derp;Password=derp").Options);
        var entity = db.Model.FindEntityType(typeof(SupplierItem))!;
        var price = entity.FindProperty(nameof(SupplierItem.UnitPrice))!;
        Assert.That(price.GetPrecision(), Is.EqualTo(19));
        Assert.That(price.GetScale(), Is.EqualTo(4));
        Assert.That(entity.FindProperty(nameof(SupplierItem.VendorItemNumber))!.IsNullable, Is.False);
        Assert.That(entity.GetIndexes().Any(i => i.IsUnique && i.GetFilter() == "is_preferred"), Is.True);
        var order = new PurchaseOrder(Guid.NewGuid(), new DateOnly(2026, 1, 1));
        var line = order.AddLine(Guid.NewGuid(), 1, 2, "RETAINED");
        order.ChangeLine(line.Id, 2, 3);
        Assert.That(line.VendorItemNumber, Is.EqualTo("RETAINED"));
    }

    [TestCase(0, 1)]
    [TestCase(-1, 1)]
    [TestCase(1, -1)]
    [TestCase(0.00001, 1)]
    [TestCase(1, 0.00001)]
    [TestCase(1000000000000000.0, 1)]
    [TestCase(1, 1000000000000000.0)]
    public void Invalid_amounts_do_not_add_a_line(decimal quantity, decimal cost)
    {
        var order = new PurchaseOrder(Guid.NewGuid(), new DateOnly(2026, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => order.AddLine(Guid.NewGuid(), quantity, cost));
        Assert.That(order.Lines, Is.Empty);
        Assert.That(order.AddLine(Guid.NewGuid(), 1, 1).LineNumber, Is.EqualTo(1));
    }

    [Test]
    public void Empty_references_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new PurchaseOrder(Guid.Empty, default));
        var order = new PurchaseOrder(Guid.NewGuid(), default);
        Assert.Throws<ArgumentException>(() => order.AddLine(Guid.Empty, 1, 1));
        Assert.That(order.Lines, Is.Empty);
    }

    [Test]
    public void Registration_uses_shared_audit_and_concurrency_conventions()
    {
        var collection = new ServiceCollection();
        collection.AddDerpPurchasing(options => options.ConnectionString =
            "Host=localhost;Database=unused;Username=derp;Password=derp");
        using var services = collection.BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<PurchasingDbContext>();
        foreach (var type in new[] { typeof(PurchaseOrder), typeof(PurchaseOrderLine) })
        {
            var entity = context.Model.FindEntityType(type)!;
            Assert.Multiple(() =>
            {
                Assert.That(entity.GetSchema(), Is.EqualTo("purchasing"));
                Assert.That(entity.FindProperty(nameof(Entity<Guid>.Version))!.IsConcurrencyToken, Is.True);
                Assert.That(entity.FindProperty(nameof(Entity<Guid>.CreatedAt)), Is.Not.Null);
            });
        }
    }
}
