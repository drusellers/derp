using DERP.Data;

namespace DERP.Purchasing;

/// <summary>A purchase commitment, not a vendor invoice, receipt or GL posting.</summary>
public sealed class PurchaseOrder : Entity<Guid>
{
    private readonly List<PurchaseOrderLine> lines = [];
    private PurchaseOrder() { }

    public PurchaseOrder(Guid vendorId, DateOnly orderDate)
    {
        if (vendorId == Guid.Empty)
            throw new ArgumentException("A vendor is required.", nameof(vendorId));
        Id = Guid.NewGuid();
        VendorId = vendorId;
        OrderDate = orderDate;
    }

    public string Number { get; private set; } = string.Empty;
    public Guid VendorId { get; private set; }
    public DateOnly OrderDate { get; private set; }
    public IReadOnlyCollection<PurchaseOrderLine> Lines => lines.AsReadOnly();

    /// <summary>Pass the agreed unit cost explicitly; item master changes must not change this snapshot.</summary>
    public PurchaseOrderLine AddLine(Guid itemId, decimal quantity, decimal unitCost)
    {
        var lineNumber = lines.Count == 0 ? 1 : checked(lines.Max(l => l.LineNumber) + 1);
        var line = new PurchaseOrderLine(Id, lineNumber, itemId, quantity, unitCost);
        lines.Add(line);
        return line;
    }
}
