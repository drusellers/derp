using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Warehouse;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Bins;

public sealed class EditModel(WarehouseDbContext db, WarehouseOperations operations, IOperationAuthorizer authorizer) : WritePageModel
{
    public Bin Bin { get; private set; } = null!;
    public WarehouseFacility Warehouse { get; private set; } = null!;
    [BindProperty] public InputModel Input { get; set; } = new();
    public sealed class InputModel
    {
        public Guid Version { get; set; }
        public Guid WarehouseVersion { get; set; }
        [Required, StringLength(50)] public string Code { get; set; } = "";
        [Required, StringLength(200)] public string Name { get; set; } = "";
        public bool IsActive { get; set; }
    }

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Bin = (await db.Bins.AsNoTracking().SingleOrDefaultAsync(b => b.Id == id, ct))!;
        if (Bin is null) return false;
        Warehouse = await db.Warehouses.AsNoTracking().SingleAsync(w => w.Id == Bin.WarehouseId, ct);
        return true;
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadWarehouse", id, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!await authorizer.IsAllowed("ReadWarehouse", Warehouse.Id, ct)) return StatusCode(403);
        Input = new() { Version = Bin.Version, WarehouseVersion = Warehouse.Version, Code = Bin.Code, Name = Bin.Name, IsActive = Bin.IsActive };
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("MaintainWarehouse", id, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!await authorizer.IsAllowed("MaintainWarehouse", Warehouse.Id, ct)) return StatusCode(403);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(() => operations.EditBin(Warehouse.Id, Input.WarehouseVersion, id, Input.Version,
            Input.Code, Input.Name, Input.IsActive, ct));
        return saved ? RedirectToPage(new { id }) : Page();
    }
}
