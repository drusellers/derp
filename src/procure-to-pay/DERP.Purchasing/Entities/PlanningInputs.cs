using DERP.Data;

namespace DERP.Purchasing;

/// <summary>Mutable delivery expectation, not a change to agreed commercial terms.</summary>
public sealed class PurchaseLineSchedule : Entity<Guid>
{
    private PurchaseLineSchedule() { }
    internal PurchaseLineSchedule(Guid lineId, Guid locationId, DateOnly expectedDate)
    {
        Id = lineId; PurchaseOrderLineId = lineId; Reschedule(locationId, expectedDate);
    }
    public Guid PurchaseOrderLineId { get; private set; }
    public Guid LocationId { get; private set; }
    public DateOnly ExpectedDate { get; private set; }
    internal void Reschedule(Guid locationId, DateOnly date)
    {
        if (locationId == Guid.Empty || date == default) throw new ArgumentException("Location and expected date are required.");
        LocationId = locationId; ExpectedDate = date;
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
    internal void SetLeadTime(int days)
    {
        if (days < 0 || days > 3650) throw new ArgumentOutOfRangeException(nameof(days));
        LeadTimeDays = days;
    }
}
