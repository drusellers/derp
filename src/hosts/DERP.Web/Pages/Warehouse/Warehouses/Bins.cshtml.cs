using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Warehouse;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Warehouses;

public sealed class BinsModel(WarehouseDbContext db, WarehouseOperations operations, IOperationAuthorizer authorizer) : WritePageModel
{
    public WarehouseFacility Warehouse { get; private set; } = null!;
    public IReadOnlyList<Bin> Bins { get; private set; } = [];
    [BindProperty] public Guid Version { get; set; }
    [BindProperty, StringLength(50)] public string? Code { get; set; }
    [BindProperty, StringLength(200)] public string? Name { get; set; }

    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Warehouse = (await db.Warehouses.AsNoTracking().SingleOrDefaultAsync(w => w.Id == id, ct))!;
        if (Warehouse is null) return false;
        Bins = await db.Bins.AsNoTracking().Where(b => b.WarehouseId == id).OrderBy(b => b.Code).Take(1000).ToListAsync(ct);
        return true;
    }

    private async Task<bool> CanRead(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadWarehouse", Warehouse.Id, ct)) return false;
        foreach (var bin in Bins)
            if (!await authorizer.IsAllowed("ReadWarehouse", bin.Id, ct)) return false;
        return true;
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadWarehouse", id, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!await CanRead(ct)) return StatusCode(403);
        Version = Warehouse.Version;
        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("MaintainWarehouse", id, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!await CanRead(ct)) return StatusCode(403);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () => await operations.AddBin(id, Version, Code ?? "", Name ?? "", ct));
        if (saved) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostDefaultAsync(Guid id, Guid binId, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("MaintainWarehouse", id, ct)
            || !await authorizer.IsAllowed("MaintainWarehouse", binId, ct)) return StatusCode(403);
        if (!await Load(id, ct)) return NotFound();
        if (!await CanRead(ct)) return StatusCode(403);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(() => operations.ChangeDefaultBin(id, Version, binId, ct));
        if (saved) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }
}
