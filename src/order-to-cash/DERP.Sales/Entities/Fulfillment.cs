using DERP.Data;

namespace DERP.Sales;

/// <summary>Current logistics schedule, separate from immutable commercial order content.</summary>
public sealed class SalesLineSchedule : Entity<Guid>
{
    private SalesLineSchedule() { }
    internal SalesLineSchedule(Guid lineId, Guid locationId, DateOnly needDate)
    {
        Id = lineId; SalesOrderLineId = lineId; Reschedule(locationId, needDate);
    }
    public Guid SalesOrderLineId { get; private set; }
    public Guid LocationId { get; private set; }
    public DateOnly NeedDate { get; private set; }
    internal void Reschedule(Guid locationId, DateOnly needDate)
    {
        if (locationId == Guid.Empty || needDate == default) throw new ArgumentException("Location and need date are required.");
        LocationId = locationId; NeedDate = needDate;
    }
}

/// <summary>Immutable posted quantity shipment. No inventory valuation or COGS is implied.</summary>
public sealed class Shipment : Entity<Guid>
{
    private readonly List<ShipmentLine> lines = [];
    private Shipment() { }
    internal Shipment(Guid id, Guid orderId, DateOnly date, string? freightProvider = null)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || date == default) throw new ArgumentException("Shipment, order and date are required.");
        if (freightProvider is { Length: > 100 }) throw new ArgumentException("Freight provider must be at most 100 characters.");
        Id = id; SalesOrderId = orderId; ShipmentDate = date;
        FreightProvider = string.IsNullOrWhiteSpace(freightProvider) ? null : freightProvider.Trim();
    }
    public Guid SalesOrderId { get; private set; }
    public DateOnly ShipmentDate { get; private set; }
    public string? FreightProvider { get; private set; }
    public IReadOnlyCollection<ShipmentLine> Lines => lines.AsReadOnly();
    internal void AddLine(Guid lineId, Guid itemId, Guid locationId, Guid movementId, decimal quantity, string description, string unit)
        => lines.Add(new ShipmentLine(Id, lineId, itemId, locationId, movementId, quantity, description, unit));
}

public sealed class ShipmentLine : Entity<Guid>
{
    private ShipmentLine() { }
    internal ShipmentLine(Guid shipmentId, Guid lineId, Guid itemId, Guid locationId, Guid movementId, decimal quantity, string description, string unit)
    {
        if (new[] { shipmentId, lineId, itemId, locationId, movementId }.Contains(Guid.Empty)
            || quantity <= 0 || quantity > 999999999999999.9999m || decimal.Round(quantity, 4) != quantity
            || string.IsNullOrWhiteSpace(description) || description.Length > 200
            || string.IsNullOrWhiteSpace(unit) || unit.Length > 20)
            throw new ArgumentException("Invalid shipment line or snapshots.");
        Id = Guid.NewGuid(); ShipmentId = shipmentId; SalesOrderLineId = lineId;
        ItemId = itemId; LocationId = locationId; StockMovementId = movementId;
        Quantity = quantity; Description = description; StockingUnit = unit;
    }
    public Guid ShipmentId { get; private set; }
    public Guid SalesOrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid LocationId { get; private set; }
    public Guid StockMovementId { get; private set; }
    public decimal Quantity { get; private set; }
    public string Description { get; private set; } = "";
    public string StockingUnit { get; private set; } = "";
}
