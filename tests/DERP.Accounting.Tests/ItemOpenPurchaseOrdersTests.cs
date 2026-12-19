using DERP.Inventory;
using DERP.Purchasing;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.Accounting.Tests;

public sealed partial class PurchasingAccountingTests
{
    [Test]
    public async Task Item_open_purchase_orders_show_only_accepted_unreceived_item_lines_in_arrival_order()
    {
        var warehouses = contexts.OfType<WarehouseDbContext>().Single();
        var overflow = new WarehouseFacility("Overflow warehouse");
        warehouses.Add(overflow); await warehouses.SaveChangesAsync();
        var inventory = contexts.OfType<InventoryDbContext>().Single();
        var unrelated = new Item("Unrelated item");
        inventory.Add(unrelated); await inventory.SaveChangesAsync();
        await workflow.SetSupplierItem(vendor.Id, unrelated.Id, 0, 5, "UNRELATED");

        async Task<Guid> Create(PurchaseOrderStatus status, Guid? itemId = null)
        {
            var id = Guid.NewGuid();
            await workflow.CreatePurchaseOrder(id, vendor.Id, Date.AddDays(-3));
            await workflow.AddPurchaseOrderLine(Guid.NewGuid(), id, itemId ?? item.Id, 3, 5);
            if (status == PurchaseOrderStatus.Cancelled) await workflow.CancelPurchaseOrder(Guid.NewGuid(), id, "Not needed");
            if (status is PurchaseOrderStatus.Accepted or PurchaseOrderStatus.PendingApproval)
            {
                var submitted = await workflow.SubmitPurchaseOrder(Guid.NewGuid(), id);
                if (status == PurchaseOrderStatus.Accepted)
                    await workflow.ApprovePurchaseOrder(Guid.NewGuid(), id, submitted.OrderVersion, submitted.Id);
            }
            return id;
        }

        await Create(PurchaseOrderStatus.Draft);
        await Create(PurchaseOrderStatus.PendingApproval);
        await Create(PurchaseOrderStatus.Cancelled);
        await Create(PurchaseOrderStatus.Accepted, unrelated.Id);
        var unscheduled = await Create(PurchaseOrderStatus.Accepted);
        var overdue = await Create(PurchaseOrderStatus.Accepted);
        var overdueLine = (await workflow.OrderLineage(overdue)).Lines.Single().OrderLineId;
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), overdue, overdueLine, overflow.Id, Date.AddDays(-1));
        await workflow.SchedulePurchaseOrderLine(Guid.NewGuid(), order.Id, lineId, warehouse.Id, Date.AddDays(2));
        await Receive(4);
        var inquiry = new ItemOpenPurchaseOrdersInquiry(Po, new Allow(), new FixedTime());
        var result = await inquiry.Read(item.Id);
        var numbers = await Po.PurchaseOrders.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Number);
        Assert.That(result.AsOf, Is.EqualTo(Date));
        Assert.That(result.Lines, Is.EqualTo(new ItemOpenPurchaseLine[]
        {
            new(numbers[overdue], 1, 3, Date.AddDays(-1), overflow.Id),
            new(numbers[order.Id], 1, 6, Date.AddDays(2), warehouse.Id),
            new(numbers[unscheduled], 1, 3, null, null)
        }));
        Assert.That(result.HasMore, Is.False);
        await Receive(6);
        Assert.That((await inquiry.Read(item.Id)).Lines.Select(l => l.OrderNumber), Does.Not.Contain(numbers[order.Id]));
        var invoice = await Prepare();
        await workflow.PostVendorInvoice(Guid.NewGuid(), invoice.Id, Date);
        await workflow.ClosePurchaseOrder(Guid.NewGuid(), order.Id);
        Assert.That((await inquiry.Read(item.Id)).Lines.Select(l => l.OrderNumber), Does.Not.Contain(numbers[order.Id]));
        foreach (var verb in new[] { "ReadItem", "ReadPurchaseOrder", "ReadWarehouse" })
            Assert.ThrowsAsync<UnauthorizedAccessException>(() => new ItemOpenPurchaseOrdersInquiry(Po, new Deny(verb), new FixedTime()).Read(item.Id));
    }
}
