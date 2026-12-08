using DERP.Abstractions;
using DERP.Customers;
using DERP.Inventory;
using DERP.Vendors;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.UserInterfaceManagement;

public sealed record RecordIdentity(string Number, string Name);
/// <summary>Authorized identity-only projection for layout editing; no widget/business inquiry loading.</summary>
public sealed class RecordIdentityReader(CustomersDbContext customers, VendorsDbContext vendors, InventoryDbContext items,
    WarehouseDbContext warehouses, IOperationAuthorizer authorizer)
{
    public async Task<RecordIdentity?> Read(RecordScreenDefinition screen, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(screen.ReadPermission, id, ct)) throw new UnauthorizedAccessException();
        return screen.Key switch
        {
            ScreenKeys.CustomerDetail => await customers.Customers.AsNoTracking().Where(x => x.Id == id).Select(x => new RecordIdentity(x.Number, x.Name)).SingleOrDefaultAsync(ct),
            "purchasing.vendors.detail" => await vendors.Vendors.AsNoTracking().Where(x => x.Id == id).Select(x => new RecordIdentity(x.Number, x.Name)).SingleOrDefaultAsync(ct),
            "inventory.items.detail" => await items.Items.AsNoTracking().Where(x => x.Id == id).Select(x => new RecordIdentity(x.Number, x.Name)).SingleOrDefaultAsync(ct),
            "warehouse.warehouses.detail" => await warehouses.Warehouses.AsNoTracking().Where(x => x.Id == id).Select(x => new RecordIdentity(x.Code, x.Name)).SingleOrDefaultAsync(ct),
            _ => throw new ArgumentException("Unknown record screen.")
        };
    }
}
