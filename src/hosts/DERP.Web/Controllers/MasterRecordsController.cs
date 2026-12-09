using DERP.Web.Widgets.MasterRecords;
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
    [Screen(VendorScreens.Detail)]
    public async Task<IActionResult> Vendor(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadVendor", id, ct)) return StatusCode(403);
        using var activity = UiDiagnostics.Start("context.resolve", VendorScreens.Detail);
        var row = await vendors.Vendors.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? NotFound() : View("/Views/EntityRecords/Detail.cshtml", new VendorScreenContext(row, screens.Find(VendorScreens.Detail)!));
    }
    [HttpGet("/master-data/items/{id:guid}", Name = "item.detail")]
    [Screen(ItemScreens.Detail)]
    public async Task<IActionResult> Item(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadItem", id, ct)) return StatusCode(403);
        using var activity = UiDiagnostics.Start("context.resolve", ItemScreens.Detail);
        var row = await items.Items.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? NotFound() : View("/Views/EntityRecords/Detail.cshtml", new ItemScreenContext(row, screens.Find(ItemScreens.Detail)!));
    }
    [HttpGet("/warehouse/warehouses/{id:guid}", Name = "warehouse.detail")]
    [Screen(WarehouseScreens.Detail)]
    public async Task<IActionResult> Warehouse(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadWarehouse", id, ct)) return StatusCode(403);
        using var activity = UiDiagnostics.Start("context.resolve", WarehouseScreens.Detail);
        var row = await warehouses.Warehouses.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
        return row is null ? NotFound() : View("/Views/EntityRecords/Detail.cshtml", new WarehouseScreenContext(row, screens.Find(WarehouseScreens.Detail)!));
    }
}
