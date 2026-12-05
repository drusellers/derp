using DERP.Data;

namespace DERP.Sales;

public sealed class SalesOrderLine : Entity<Guid>
{
    private SalesOrderLine() { }

    internal SalesOrderLine(Guid salesOrderId, int lineNumber, Guid itemId, decimal quantity, decimal unitPrice)
    {
        if (itemId == Guid.Empty)
            throw new ArgumentException("An inventory item is required.", nameof(itemId));
        ValidateAmount(quantity, true, nameof(quantity));
        ValidateAmount(unitPrice, false, nameof(unitPrice));
        Id = Guid.NewGuid();
        SalesOrderId = salesOrderId;
        LineNumber = lineNumber;
        ItemId = itemId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public Guid SalesOrderId { get; private set; }
    public int LineNumber { get; private set; }
    public Guid ItemId { get; private set; }
    public decimal Quantity { get; private set; }
    public decimal UnitPrice { get; private set; }

    internal void Change(decimal quantity, decimal unitPrice)
    {
        ValidateAmount(quantity, true, nameof(quantity));
        ValidateAmount(unitPrice, false, nameof(unitPrice));
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    internal static void ValidateAmount(decimal value, bool positive, string parameter)
    {
        if (value < 0 || (positive && value == 0) || value > 999999999999999.9999m
            || decimal.Round(value, 4) != value)
            throw new ArgumentOutOfRangeException(parameter,
                "Value must fit numeric(19,4) without rounding; quantity must be positive and price nonnegative.");
    }
}
