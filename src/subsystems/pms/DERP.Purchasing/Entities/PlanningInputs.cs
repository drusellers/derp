using DERP.Data;

namespace DERP.Purchasing;

/// <summary>Mutable delivery expectation, not a change to agreed commercial terms.</summary>
public sealed class PurchaseLineSchedule : Entity<Guid>
{
    private PurchaseLineSchedule() { }
    internal PurchaseLineSchedule(Guid lineId, Guid warehouseId, DateOnly expectedDate)
    {
        Id = lineId; PurchaseOrderLineId = lineId; Reschedule(warehouseId, expectedDate);
    }
    public Guid PurchaseOrderLineId { get; private set; }
    public Guid WarehouseId { get; private set; }
    public DateOnly ExpectedDate { get; private set; }
    internal void Reschedule(Guid warehouseId, DateOnly date)
    {
        if (warehouseId == Guid.Empty || date == default) throw new ArgumentException("Warehouse and expected date are required.");
        WarehouseId = warehouseId; ExpectedDate = date;
    }
}

public sealed class SupplierItem : Entity<Guid>
{
    private SupplierItem() { }
    internal SupplierItem(Guid vendorId, Guid itemId, int leadTimeDays)
    {
        if (vendorId == Guid.Empty || itemId == Guid.Empty) throw new ArgumentException("Vendor and item are required.");
        Id = Guid.NewGuid(); VendorId = vendorId; ItemId = itemId; SetLeadTime(leadTimeDays);
    }
    public Guid VendorId { get; private set; }
    public Guid ItemId { get; private set; }
    public int LeadTimeDays { get; private set; }
    public decimal UnitPrice { get; private set; }
    public string VendorItemNumber { get; private set; } = "";
    public bool IsPreferred { get; private set; }

    internal void SetCommercialTerms(decimal unitPrice, string vendorItemNumber, bool isPreferred)
    {
        if (unitPrice < 0 || unitPrice > 999999999999999.9999m || decimal.Round(unitPrice, 4) != unitPrice)
            throw new ArgumentOutOfRangeException(nameof(unitPrice), "Price must fit numeric(19,4) without rounding.");
        var number = vendorItemNumber?.Trim();
        if (string.IsNullOrEmpty(number) || number.Length > 100)
            throw new ArgumentException("Vendor item number is required (maximum 100 characters).", nameof(vendorItemNumber));
        UnitPrice = unitPrice; VendorItemNumber = number; IsPreferred = isPreferred;
    }

    internal void SetPreferred(bool preferred) => IsPreferred = preferred;

    internal void SetLeadTime(int days)
    {
        if (days < 0 || days > 3650) throw new ArgumentOutOfRangeException(nameof(days));
        LeadTimeDays = days;
    }
}
