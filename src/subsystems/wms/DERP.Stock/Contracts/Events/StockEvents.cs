using DERP.Abstractions.Events;
using DERP.Abstractions.Modules;

namespace DERP.Stock;

public sealed record StockMovementFact(Guid MovementId, Guid ItemId, Guid? SourceWarehouseId, Guid? DestinationWarehouseId,
    Guid? SourceBinId, Guid? DestinationBinId, decimal Quantity, string StockingUnit, DateOnly MovementDate) : IIntegrationEvent;
public sealed record StockEventProvenance(Guid? CorrelationId, IReadOnlyList<EventEntityReference> Entities);

public static class StockEvents
{
    public const string Received = "derp.wms.stock.received.v1";
    public const string Issued = "derp.wms.stock.issued.v1";
    public const string Adjusted = "derp.wms.stock.adjusted.v1";
    public const string Transferred = "derp.wms.stock.transferred.v1";
    public static string Type(StockMovementKind kind) => kind switch
    {
        StockMovementKind.Receipt => Received, StockMovementKind.Issue => Issued,
        StockMovementKind.Adjustment => Adjusted, StockMovementKind.Transfer => Transferred,
        _ => throw new ArgumentException("Unknown movement kind.")
    };
    public static IReadOnlyList<ModuleEventDefinition> Definitions { get; } = Array.AsReadOnly(new[] { Received, Issued, Adjusted, Transferred }
        .Select(type => ModuleEvent.Publishes<StockMovementFact>(type, type.Split('.')[3] + " stock", "A posted immutable quantity movement, not valuation or an invented shipment fact.",
            "wms.stock.movement", ["wms.stock.movement", "ims.inventory.item", "wms.warehouse", "wms.bin", "oms.sales.order", "oms.sales.shipment", "pms.purchasing.order", "pms.purchasing.receipt"])).ToArray());
}
