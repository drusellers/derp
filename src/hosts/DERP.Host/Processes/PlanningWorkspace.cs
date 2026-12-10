using DERP.Abstractions;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Vendors;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Processes;

/// <summary>Exact public-key resolution for human-facing forms; UUIDs remain domain identities.</summary>
public sealed record PlanningLookupOption(string Value, string Label);

public sealed class PlanningWorkspace(InventoryDbContext items, WarehouseDbContext warehouses, VendorsDbContext vendors,
    IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyList<PlanningLookupOption>> Suggestions(string kind, string? query, CancellationToken ct)
    {
        var term = query?.Trim() ?? "";
        if (kind is not ("items" or "warehouses") || term.Length > 200)
            throw new ArgumentException("Choose items or warehouses and search with at most 200 characters.");
        var pattern = "%" + term + "%";
        var candidates = kind == "items"
            ? await items.Items.AsNoTracking()
                .Where(i => EF.Functions.ILike(i.Number, pattern) || EF.Functions.ILike(i.Name, pattern))
                .OrderBy(i => i.Number).Select(i => new { i.Id, Value = i.Number, Label = i.Number + " · " + i.Name }).Take(20).ToListAsync(ct)
            : await warehouses.Warehouses.AsNoTracking()
                .Where(l => EF.Functions.ILike(l.Code, pattern) || EF.Functions.ILike(l.Name, pattern))
                .OrderBy(l => l.Code).Select(l => new { l.Id, Value = l.Code, Label = l.Code + " · " + l.Name + (l.IsActive ? "" : " (inactive)") }).Take(20).ToListAsync(ct);
        var result = new List<PlanningLookupOption>();
        foreach (var row in candidates)
            if (await authorizer.IsAllowed("ReadPlanning", row.Id, ct) && await authorizer.IsAllowed("ReadStock", row.Id, ct))
                result.Add(new(row.Value, row.Label));
        return result;
    }

    public async Task<Guid> Item(string number, CancellationToken ct) =>
        await items.Items.AsNoTracking().Where(i => i.Number == DERP.Inventory.Item.NormalizeNumber(number))
            .Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Item number was not found.");
    public async Task<Guid> WarehouseFacility(string code, CancellationToken ct) =>
        await warehouses.Warehouses.AsNoTracking().Where(l => l.Code == DERP.Warehouse.WarehouseFacility.NormalizeCode(code))
            .Select(l => (Guid?)l.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("WarehouseFacility code was not found.");
    public async Task<Guid> Vendor(string number, CancellationToken ct) =>
        await vendors.Vendors.AsNoTracking().Where(v => v.Number == DERP.Vendors.Vendor.NormalizeNumber(number))
            .Select(v => (Guid?)v.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Vendor number was not found.");
}
