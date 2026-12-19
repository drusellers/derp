using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.ModuleDeclarations;
using Microsoft.EntityFrameworkCore;

namespace DERP.Purchasing;

public sealed record ItemOpenPurchaseLine(string OrderNumber, int LineNumber, decimal OpenQuantity,
    DateOnly? ExpectedArrival, Guid? WarehouseId);
public sealed record ItemOpenPurchaseOrders(DateOnly AsOf, IReadOnlyList<ItemOpenPurchaseLine> Lines, bool HasMore);

/// <summary>Expected receipts for one item; neither a stock balance nor a promise.</summary>
public sealed class ItemOpenPurchaseOrdersInquiry(PurchasingDbContext db, IOperationAuthorizer authorizer, TimeProvider clock)
{
    public const int Limit = 50;

    public async Task<ItemOpenPurchaseOrders> Read(Guid itemId, CancellationToken ct = default)
    {
        using var execution = OperationExecution.BeginOperation(PurchasingModule.QualifiedKey, PurchasingPublicSurface.ReadItemOpenPurchaseOrders);
        if (itemId == Guid.Empty) throw new ArgumentException("An item is required.", nameof(itemId));
        await Require("ReadItem", itemId, ct);
        var asOf = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var rows = await (from line in db.PurchaseOrderLines.AsNoTracking()
                          join order in db.PurchaseOrders.AsNoTracking() on line.PurchaseOrderId equals order.Id
                          where line.ItemId == itemId && order.Status == PurchaseOrderStatus.Accepted
                          join schedule in db.LineSchedules.AsNoTracking() on line.Id equals schedule.PurchaseOrderLineId into schedules
                          from schedule in schedules.DefaultIfEmpty()
                          let arrival = (DateOnly?)schedule.ExpectedDate
                          let warehouse = (Guid?)schedule.WarehouseId
                          let open = line.Quantity - (db.ReceiptLines.Where(r => r.PurchaseOrderLineId == line.Id)
                              .Sum(r => (decimal?)r.Quantity) ?? 0m)
                          where open > 0
                          orderby arrival == null, arrival, order.Number, order.Id, line.LineNumber, line.Id
                          select new { OrderId = order.Id, order.Number, line.LineNumber, Open = open, Arrival = arrival, Warehouse = warehouse })
            .Take(Limit + 1).ToListAsync(ct);
        foreach (var id in rows.Select(r => r.OrderId).Distinct()) await Require("ReadPurchaseOrder", id, ct);
        foreach (var id in rows.Select(r => r.Warehouse).OfType<Guid>().Distinct()) await Require("ReadWarehouse", id, ct);
        return new(asOf, rows.Take(Limit).Select(r => new ItemOpenPurchaseLine(r.Number, r.LineNumber, r.Open, r.Arrival, r.Warehouse)).ToArray(),
            rows.Count > Limit);
    }

    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct))
            throw new UnauthorizedAccessException("Incoming purchase order access denied.");
    }
}
