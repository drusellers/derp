using DERP.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace DERP.Sales.Tests;

public sealed class SalesOrderTests
{
    [Test]
    public void Header_and_lines_capture_stable_references_and_agreed_prices()
    {
        var customerId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var date = new DateOnly(2026, 10, 20);
        var order = new SalesOrder(customerId, date);
        var first = order.AddLine(itemId, 2.5m, 12.3456m);
        var second = order.AddLine(itemId, 1m, 0m);
        Assert.Multiple(() =>
        {
            Assert.That(order.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(order.Number, Is.Empty);
            Assert.That(order.CustomerId, Is.EqualTo(customerId));
            Assert.That(order.OrderDate, Is.EqualTo(date));
            Assert.That(order.Lines, Has.Count.EqualTo(2));
            Assert.That(first.Id, Is.Not.EqualTo(second.Id));
            Assert.That(first.SalesOrderId, Is.EqualTo(order.Id));
            Assert.That(first.ItemId, Is.EqualTo(itemId));
            Assert.That(first.LineNumber, Is.EqualTo(1));
            Assert.That(second.LineNumber, Is.EqualTo(2));
            Assert.That(first.Quantity, Is.EqualTo(2.5m));
            Assert.That(first.UnitPrice, Is.EqualTo(12.3456m));
        });
    }

    [Test]
    public void Draft_lines_can_be_updated_and_deleted_without_renumbering_remaining_lines()
    {
        var order = new SalesOrder(Guid.NewGuid(), new DateOnly(2026, 1, 1));
        var first = order.AddLine(Guid.NewGuid(), 2, 10);
        var second = order.AddLine(Guid.NewGuid(), 1, 5);
        order.ChangeLine(first.Id, 3, 12);
        Assert.That(order.Total, Is.EqualTo(41));
        order.RemoveLine(first.Id);
        Assert.That(order.Total, Is.EqualTo(5));
        Assert.That(order.Lines.Single().LineNumber, Is.EqualTo(2));
        Assert.Throws<ArgumentException>(() => order.RemoveLine(first.Id));
        order.RemoveLine(second.Id);
        Assert.That(order.Total, Is.Zero);
        Assert.That(order.Lines, Is.Empty);
    }

    [Test]
    public void Accepted_lines_cannot_be_updated_or_deleted()
    {
        var order = new SalesOrder(Guid.NewGuid(), default);
        var line = order.AddLine(Guid.NewGuid(), 1, 10);
        order.Submit(true, true);
        Assert.Throws<InvalidOperationException>(() => order.ChangeLine(line.Id, 2, 10));
        Assert.Throws<InvalidOperationException>(() => order.RemoveLine(line.Id));
        Assert.That(order.Total, Is.EqualTo(10));
    }

    [TestCase(0, 1)]
    [TestCase(-1, 1)]
    [TestCase(1, -1)]
    [TestCase(0.00001, 1)]
    [TestCase(1, 0.00001)]
    [TestCase(1000000000000000.0, 1)]
    [TestCase(1, 1000000000000000.0)]
    public void Invalid_amounts_do_not_add_a_line(decimal quantity, decimal price)
    {
        var order = new SalesOrder(Guid.NewGuid(), new DateOnly(2026, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => order.AddLine(Guid.NewGuid(), quantity, price));
        Assert.That(order.Lines, Is.Empty);
        Assert.That(order.AddLine(Guid.NewGuid(), 1, 1).LineNumber, Is.EqualTo(1));
    }

    [TestCase(null, null)]
    [TestCase("", null)]
    [TestCase("   ", null)]
    [TestCase("  PO-Ab/123  ", "PO-Ab/123")]
    public void Customer_purchase_order_number_is_optional_and_trimmed(string? input, string? expected)
    {
        var order = new SalesOrder(Guid.NewGuid(), default, input);
        Assert.That(order.CustomerPurchaseOrderNumber, Is.EqualTo(expected));
    }

    [Test]
    public void Customer_purchase_order_number_is_limited_to_50_characters()
    {
        Assert.That(new SalesOrder(Guid.NewGuid(), default, new string('A', 50)).CustomerPurchaseOrderNumber,
            Has.Length.EqualTo(50));
        Assert.Throws<ArgumentException>(() => new SalesOrder(Guid.NewGuid(), default, new string('A', 51)));
    }

    [Test]
    public void Empty_references_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => new SalesOrder(Guid.Empty, default));
        var order = new SalesOrder(Guid.NewGuid(), default);
        Assert.Throws<ArgumentException>(() => order.AddLine(Guid.Empty, 1, 1));
        Assert.That(order.Lines, Is.Empty);
    }

    [Test]
    public void Registration_uses_shared_audit_and_concurrency_conventions()
    {
        var collection = new ServiceCollection();
        collection.AddDerpSales(options => options.ConnectionString =
            "Host=localhost;Database=unused;Username=derp;Password=derp");
        using var services = collection.BuildServiceProvider(validateScopes: true);
        using var scope = services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        foreach (var type in new[] { typeof(SalesOrder), typeof(SalesOrderLine) })
        {
            var entity = context.Model.FindEntityType(type)!;
            Assert.Multiple(() =>
            {
                Assert.That(entity.GetSchema(), Is.EqualTo("sales"));
                Assert.That(entity.FindProperty(nameof(Entity<Guid>.Version))!.IsConcurrencyToken, Is.True);
                Assert.That(entity.FindProperty(nameof(Entity<Guid>.CreatedAt)), Is.Not.Null);
            });
        }
    }
}
