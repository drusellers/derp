using DERP.Abstractions;
using DERP.Inventory;
using DERP.Vendors;
using DERP.Warehouse;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Controllers;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Master)]
public sealed class MasterRecordsController(VendorsDbContext vendors, InventoryDbContext items, WarehouseDbContext warehouses,
    RecordScreenRegistry screens, IOperationAuthorizer authorizer) : Controller
{
    [HttpGet("/master-data/vendors/{id:guid}", Name = "vendor.detail")]
    [Screen("purchasing.vendors.detail")]
    public async Task<IActionResult> Vendor(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadVendor", id, ct)) return StatusCode(403);
        using var activity = UiDiagnostics.Start("context.resolve", "purchasing.vendors.detail");
        var row = await vendors.Vendors.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? NotFound() : View("/Views/EntityRecords/Detail.cshtml", new VendorScreenContext(row, screens.Find("purchasing.vendors.detail")!));
    }
    [HttpGet("/master-data/items/{id:guid}", Name = "item.detail")]
    [Screen("inventory.items.detail")]
    public async Task<IActionResult> Item(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadItem", id, ct)) return StatusCode(403);
        using var activity = UiDiagnostics.Start("context.resolve", "inventory.items.detail");
        var row = await items.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? NotFound() : View("/Views/EntityRecords/Detail.cshtml", new ItemScreenContext(row, screens.Find("inventory.items.detail")!));
    }
    [HttpGet("/warehouse/warehouses/{id:guid}", Name = "warehouse.detail")]
    [Screen("warehouse.warehouses.detail")]
    public async Task<IActionResult> Warehouse(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadWarehouse", id, ct)) return StatusCode(403);
        using var activity = UiDiagnostics.Start("context.resolve", "warehouse.warehouses.detail");
        var row = await warehouses.Warehouses.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? NotFound() : View("/Views/EntityRecords/Detail.cshtml", new WarehouseScreenContext(row, screens.Find("warehouse.warehouses.detail")!));
    }
}
