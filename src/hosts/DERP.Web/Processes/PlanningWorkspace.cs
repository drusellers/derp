using DERP.Inventory;
using DERP.Locations;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Processes;

/// <summary>Exact public-key resolution for human-facing forms; UUIDs remain domain identities.</summary>
public sealed class PlanningWorkspace(InventoryDbContext items, LocationsDbContext locations, VendorsDbContext vendors)
{
    public async Task<Guid> Item(string number, CancellationToken ct) =>
        await items.Items.AsNoTracking().Where(i => i.Number == DERP.Inventory.Item.NormalizeNumber(number))
            .Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Item number was not found.");
    public async Task<Guid> Location(string code, CancellationToken ct) =>
        await locations.Locations.AsNoTracking().Where(l => l.Code == DERP.Locations.Location.NormalizeCode(code))
            .Select(l => (Guid?)l.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Location code was not found.");
    public async Task<Guid> Vendor(string number, CancellationToken ct) =>
        await vendors.Vendors.AsNoTracking().Where(v => v.Number == DERP.Vendors.Vendor.NormalizeNumber(number))
            .Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Vendor number was not found.");
}
