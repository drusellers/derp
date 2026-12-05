using DERP.Data;

namespace DERP.Purchasing;

public sealed class PurchaseOrderLine : Entity<Guid>
{
    private PurchaseOrderLine() { }

    internal PurchaseOrderLine(Guid purchaseOrderId, int lineNumber, Guid itemId, decimal quantity, decimal unitCost, string? vendorItemNumber = null)
    {
        if (itemId == Guid.Empty)
            throw new ArgumentException("An inventory item is required.", nameof(itemId));
        ValidateAmount(quantity, true, nameof(quantity));
        ValidateAmount(unitCost, false, nameof(unitCost));
        Id = Guid.NewGuid();
        PurchaseOrderId = purchaseOrderId;
        LineNumber = lineNumber;
        ItemId = itemId;
        Quantity = quantity;
        UnitCost = unitCost;
        VendorItemNumber = vendorItemNumber;
    }

    public Guid PurchaseOrderId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid ItemId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitCost { get; private set; }
    public string? VendorItemNumber { get; private set; }

    internal void Change(decimal quantity, decimal unitCost)
    {
        ValidateAmount(quantity, true, nameof(quantity));
        ValidateAmount(unitCost, false, nameof(unitCost));
        Quantity = quantity; UnitCost = unitCost;
    }

    private static void ValidateAmount(decimal value, bool positive, string parameter)
    {
        if (value < 0 || (positive && value == 0) || value > 999999999999999.9999m
            || decimal.Round(value, 4) != value)
            throw new ArgumentOutOfRangeException(parameter,
                "Value must fit numeric(19,4) without rounding; quantity must be positive and cost nonnegative.");
    }
}
