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

    public PurchaseReceiptLine AddLine(Guid orderLineId, Guid itemId, Guid warehouseId, string description,
        string stockingUnit, decimal quantity, decimal unitCost)
    {
        if (lines.Any(l => l.PurchaseOrderLineId == orderLineId))
            throw new InvalidOperationException("Receive each PO line once per receipt; split physical quantities underneath that line.");
        var line = new PurchaseReceiptLine(Id, orderLineId, itemId, warehouseId, description, stockingUnit, quantity, unitCost);
        var total = checked(Total + line.Amount);
        if (total > 99999999999999999.99m) throw new ArgumentOutOfRangeException(nameof(quantity));
        lines.Add(line); Total = total;
        return line;
    }
}

/// <summary>Commercial receipt grain: one extension/rounding and invoice-match target per PO line.</summary>
public sealed class PurchaseReceiptLine : Entity<Guid>
{
    private readonly List<PurchaseReceiptBin> bins = [];
    private PurchaseReceiptLine() { }
    internal PurchaseReceiptLine(Guid receiptId, Guid orderLineId, Guid itemId, Guid warehouseId,
        string description, string unit, decimal quantity, decimal unitCost)
    {
        if (new[] { receiptId, orderLineId, itemId, warehouseId }.Contains(Guid.Empty)
            || string.IsNullOrWhiteSpace(description) || description.Length > 200 || string.IsNullOrWhiteSpace(unit) || unit.Length > 20
            || quantity <= 0 || quantity > 999999999999999.9999m || decimal.Round(quantity, 4) != quantity
            || unitCost < 0 || unitCost > 999999999999999.9999m || decimal.Round(unitCost, 4) != unitCost)
            throw new ArgumentException("Invalid receipt line identity, quantity, cost or snapshots.");
        var amount = decimal.Round(checked(quantity * unitCost), 2, MidpointRounding.AwayFromZero);
        if (amount > 99999999999999999.99m) throw new ArgumentOutOfRangeException(nameof(unitCost));
        Id = Guid.NewGuid(); PurchaseReceiptId = receiptId; PurchaseOrderLineId = orderLineId;
        ItemId = itemId; WarehouseId = warehouseId; Description = description;
        StockingUnit = unit; Quantity = quantity; UnitCost = unitCost; Amount = amount;
    }
    public Guid PurchaseReceiptId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public Guid ItemId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public string Description { get; private set; } = "";
    public string StockingUnit { get; private set; } = "";
    public decimal Quantity { get; private set; }
    public decimal UnitCost { get; private set; }
    public decimal Amount { get; private set; }
    public IReadOnlyCollection<PurchaseReceiptBin> Bins => bins.AsReadOnly();

    public void AddBin(Guid binId, Guid movementId, decimal quantity, string warehouseCode, string binCode, string binName)
    {
        if (bins.Any(b => b.BinId == binId)) throw new InvalidOperationException("Select a receipt line/bin pair once.");
        if (quantity > Quantity - bins.Sum(b => b.Quantity)) throw new InvalidOperationException("Bin quantities exceed the commercial receipt line.");
        bins.Add(new PurchaseReceiptBin(Id, WarehouseId, binId, movementId, quantity, warehouseCode, binCode, binName));
    }
}

/// <summary>Physical receipt detail: a bin quantity and immutable Stock movement, not a second accrual line.</summary>
public sealed class PurchaseReceiptBin : Entity<Guid>
{
    private PurchaseReceiptBin() { }
    internal PurchaseReceiptBin(Guid lineId, Guid warehouseId, Guid binId, Guid movementId, decimal quantity,
        string warehouseCode, string binCode, string binName)
    {
        if (new[] { lineId, warehouseId, binId, movementId }.Contains(Guid.Empty)
            || quantity <= 0 || quantity > 999999999999999.9999m || decimal.Round(quantity, 4) != quantity
            || string.IsNullOrWhiteSpace(warehouseCode) || warehouseCode.Length > 50
            || string.IsNullOrWhiteSpace(binCode) || binCode.Length > 50
            || string.IsNullOrWhiteSpace(binName) || binName.Length > 200)
            throw new ArgumentException("Invalid receipt bin quantity, links or snapshots.");
        Id = Guid.NewGuid(); PurchaseReceiptLineId = lineId; WarehouseId = warehouseId;
        BinId = binId; StockMovementId = movementId; Quantity = quantity;
        WarehouseCode = warehouseCode; BinCode = binCode; BinName = binName;
    }
    public Guid PurchaseReceiptLineId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public Guid BinId { get; private set; }
    public Guid StockMovementId { get; private set; }
    public decimal Quantity { get; private set; }
    public string WarehouseCode { get; private set; } = "";
    public string BinCode { get; private set; } = "";
    public string BinName { get; private set; } = "";
}
