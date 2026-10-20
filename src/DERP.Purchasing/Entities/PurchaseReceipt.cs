using DERP.Data;

namespace DERP.Purchasing;

/// <summary>Posted physical receipt and retained accrual value; never a draft or cash receipt.</summary>
public sealed class PurchaseReceipt : Entity<Guid>
{
    private readonly List<PurchaseReceiptLine> lines = [];
    private PurchaseReceipt() { }
    public PurchaseReceipt(Guid id, Guid orderId, DateOnly date, Guid journalId)
    {
        if (id == Guid.Empty || orderId == Guid.Empty || journalId == Guid.Empty || date == default)
            throw new ArgumentException("Receipt, order, accounting date and journal are required.");
        Id = id; PurchaseOrderId = orderId; AccountingDate = date; JournalEntryId = journalId;
    }
    public string Number { get; private set; } = "";
    public Guid PurchaseOrderId { get; private set; }
    public DateOnly AccountingDate { get; private set; }
    public Guid JournalEntryId { get; private set; }
    public decimal Total { get; private set; }
    public IReadOnlyCollection<PurchaseReceiptLine> Lines => lines.AsReadOnly();
    public void AddLine(Guid orderLineId, Guid itemId, Guid locationId, Guid movementId, string description,
        string stockingUnit, decimal quantity, decimal unitCost)
    {
        var line = new PurchaseReceiptLine(Id, orderLineId, itemId, locationId, movementId, description, stockingUnit, quantity, unitCost);
        var total = checked(Total + line.Amount);
        if (total > 99999999999999999.99m) throw new ArgumentOutOfRangeException(nameof(quantity));
        lines.Add(line); Total = total;
    }
}

public sealed class PurchaseReceiptLine : Entity<Guid>
{
    private PurchaseReceiptLine() { }
    internal PurchaseReceiptLine(Guid receiptId, Guid orderLineId, Guid itemId, Guid locationId, Guid movementId,
        string description, string unit, decimal quantity, decimal unitCost)
    {
        if (new[] { receiptId, orderLineId, itemId, locationId, movementId }.Contains(Guid.Empty)
            || string.IsNullOrWhiteSpace(description) || description.Length > 200 || string.IsNullOrWhiteSpace(unit) || unit.Length > 20
            || quantity <= 0 || quantity > 999999999999999.9999m || decimal.Round(quantity, 4) != quantity
            || unitCost < 0 || unitCost > 999999999999999.9999m || decimal.Round(unitCost, 4) != unitCost)
            throw new ArgumentException("Invalid receipt line identity, quantity, cost or snapshots.");
        var amount = decimal.Round(checked(quantity * unitCost), 2, MidpointRounding.AwayFromZero);
        if (amount > 99999999999999999.99m) throw new ArgumentOutOfRangeException(nameof(unitCost));
        Id = Guid.NewGuid(); PurchaseReceiptId = receiptId; PurchaseOrderLineId = orderLineId;
        ItemId = itemId; LocationId = locationId; StockMovementId = movementId; Description = description;
        StockingUnit = unit; Quantity = quantity; UnitCost = unitCost; Amount = amount;
    }
    public Guid PurchaseReceiptId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid LocationId { get; private set; }
    public Guid StockMovementId { get; private set; }
    public string Description { get; private set; } = "";
    public string StockingUnit { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal Amount { get; private set; }
}
