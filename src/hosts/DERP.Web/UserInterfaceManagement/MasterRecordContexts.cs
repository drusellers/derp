using DERP.Inventory;
using DERP.Vendors;
using DERP.Warehouse;

namespace DERP.Web.UserInterfaceManagement;

public interface IMasterRecordContext
{
    RecordScreenDefinition Screen { get; }
    Guid Id { get; }
    string Number { get; }
    string Name { get; }
    string? Status { get; }
    DateTimeOffset CreatedAt { get; }
    DateTimeOffset? ModifiedAt { get; }
}
public interface IVendorScreenContext { Vendor Vendor { get; } }
public interface IItemScreenContext { Item Item { get; } }
public interface IWarehouseScreenContext { WarehouseFacility Warehouse { get; } }

public sealed record VendorScreenContext(Vendor Vendor, RecordScreenDefinition Screen) : IVendorScreenContext, IMasterRecordContext
{
    public Guid Id => Vendor.Id; public string Number => Vendor.Number; public string Name => Vendor.Name;
    public string Status => Vendor.IsActive ? "Active" : "Inactive";
    public DateTimeOffset CreatedAt => Vendor.CreatedAt; public DateTimeOffset? ModifiedAt => Vendor.ModifiedAt;
}
public sealed record ItemScreenContext(Item Item, RecordScreenDefinition Screen) : IItemScreenContext, IMasterRecordContext, DERP.EventManagement.IEventEntityContext
{
    public string EventEntityType => "ims.inventory.item"; public Guid EventEntityId => Item.Id;
    public Guid Id => Item.Id; public string Number => Item.Number; public string Name => Item.Name;
    public string? Status => null; // Item has no active-status field.
    public DateTimeOffset CreatedAt => Item.CreatedAt; public DateTimeOffset? ModifiedAt => Item.ModifiedAt;
}
public sealed record WarehouseScreenContext(WarehouseFacility Warehouse, RecordScreenDefinition Screen) : IWarehouseScreenContext, IMasterRecordContext
{
    public Guid Id => Warehouse.Id; public string Number => Warehouse.Code; public string Name => Warehouse.Name;
    public string Status => Warehouse.IsActive ? "Active" : "Inactive";
    public DateTimeOffset CreatedAt => Warehouse.CreatedAt; public DateTimeOffset? ModifiedAt => Warehouse.ModifiedAt;
}
