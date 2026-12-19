using DERP.Abstractions.Runtime;
using DERP.Purchasing;
using DERP.Warehouse;
using DERP.Web.UserInterfaceManagement;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Widgets.MasterRecords;

public sealed record IncomingPurchaseLineView(ItemOpenPurchaseLine Line, string Destination);
public sealed record ItemOpenPurchaseOrdersView(string Unit, DateOnly AsOf, IReadOnlyList<IncomingPurchaseLineView>? Lines, bool HasMore);

public sealed class ItemOpenPurchaseOrdersWidget(ItemOpenPurchaseOrdersInquiry inquiry, WarehouseDbContext warehouses, RequestDataLoader reads)
    : IWidgetLoader<IItemScreenContext, ItemOpenPurchaseOrdersView>
{
    public static readonly WidgetDefinition Definition =
        WidgetDefinition.Create<IItemScreenContext, ItemOpenPurchaseOrdersView, ItemOpenPurchaseOrdersWidget>(
            "purchasing.item-open-purchase-orders", "Open purchase orders", "DERP.Purchasing",
            "/Views/EntityRecords/Widgets/_ItemOpenPurchaseOrders.cshtml", "ReadItem", ["main"],
            c => c.Item.Id, requiredFeature: "inventory", usage: WidgetUsageDefinition.Display);

    public async Task<ItemOpenPurchaseOrdersView> LoadAsync(IItemScreenContext context, CancellationToken ct)
    {
        using var origin = OperationExecution.BeginOrigin(OperationInterface.Browser, OperationHost.Server);
        var item = context.Item;
        try
        {
            return await reads.GetAsync(Definition.Key, item.Id, Definition.Permission, item.Id, async token =>
            {
                var incoming = await inquiry.Read(item.Id, token);
                // The owning inquiry checks ReadWarehouse before returning any destination IDs.
                var ids = incoming.Lines.Select(l => l.WarehouseId).OfType<Guid>().Distinct().ToArray();
                var labels = await warehouses.Warehouses.AsNoTracking().Where(w => ids.Contains(w.Id))
                    .ToDictionaryAsync(w => w.Id, w => w.Code + " · " + w.Name, token);
                return new ItemOpenPurchaseOrdersView(item.StockingUnit, incoming.AsOf, incoming.Lines.Select(l => new IncomingPurchaseLineView(
                    l, l.WarehouseId is { } id ? labels.GetValueOrDefault(id, "Destination unavailable") : "Not scheduled")).ToArray(), incoming.HasMore);
            }, ct);
        }
        catch (UnauthorizedAccessException)
        {
            return new(item.StockingUnit, default, null, false);
        }
    }
}
