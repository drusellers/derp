using DERP.Web.Operations;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Outbound;

public sealed class NewModel(WebBusinessOperations processes, SalesDbContext sales, WarehouseDbContext warehouses,
    IOperationAuthorizer authorizer) : WritePageModel
{
    public SalesOrder Order { get; private set; } = null!;
    public IReadOnlyList<OutstandingAllocation> Grants { get; private set; } = [];
    public IReadOnlyList<WarehouseFacility> Warehouses { get; private set; } = [];
    public IReadOnlyList<Bin> Bins { get; private set; } = [];
    public string GrantLabel(OutstandingAllocation grant) =>
        $"Line {Order.Lines.Single(l => l.Id == grant.OrderLineId).LineNumber} · {Warehouses.Single(w => w.Id == grant.WarehouseId).Code}/{Bins.Single(b => b.Id == grant.BinId).Code} · {grant.Outstanding:0.####} allocated";
    [BindProperty] public InputModel Input { get; set; } = new();
    public sealed class Selection { public Guid GrantId { get; set; } public decimal Quantity { get; set; } }
    public sealed class InputModel
    {
        public Guid CommandId { get; set; }
        public Guid ShipmentId { get; set; }
        public Guid WarehouseId { get; set; }
        public bool Picking { get; set; }
        public bool Packing { get; set; }
        public Guid? StagingBinId { get; set; }
        public List<Selection> Allocations { get; set; } = [];
    }
    public async Task<IActionResult> OnGetAsync(Guid orderId, CancellationToken ct)
    {
        try { await Load(orderId, true, ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(Guid orderId, CancellationToken ct)
    {
        try
        {
            await Load(orderId, false, ct);
            if (ModelState.IsValid && await TryWriteAsync(async () =>
                await (await processes.Warehouse(ct)).Create(Input.CommandId, Input.ShipmentId, orderId, Input.WarehouseId,
                    Input.Allocations.Where(a => a.Quantity > 0).Select(a => new WorkAllocation(a.GrantId, a.Quantity)).ToArray(),
                    Input.Picking, Input.Packing, Input.StagingBinId, ct)))
                return RedirectToPage("Details", new { id = Input.ShipmentId });
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    private async Task Load(Guid orderId, bool initialize, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadOrder", orderId, ct)) throw new UnauthorizedAccessException();
        Order = await sales.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        Grants = (await (await processes.Sales(false, ct)).OrderAllocations(orderId, ct)).Where(g => g.WorkId is null).Take(200).ToArray();
        var warehouseIds = Grants.Select(g => g.WarehouseId).Distinct().ToArray();
        Warehouses = await warehouses.Warehouses.AsNoTracking().Where(w => warehouseIds.Contains(w.Id)).ToListAsync(ct);
        Bins = await warehouses.Bins.AsNoTracking().Where(b => warehouseIds.Contains(b.WarehouseId)).OrderBy(b => b.Code).Take(500).ToListAsync(ct);
        foreach (var bin in Bins)
            if (!await authorizer.IsAllowed("ReadWarehouse", bin.Id, ct)) throw new UnauthorizedAccessException();
        if (initialize) Input = new() { CommandId = Guid.NewGuid(), ShipmentId = Guid.NewGuid(),
            WarehouseId = warehouseIds.FirstOrDefault(), Allocations = Grants.Select(g => new Selection { GrantId = g.Id }).ToList() };
    }
}
