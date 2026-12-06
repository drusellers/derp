using DERP.Web.Operations;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse;

public sealed class WorkModel(WarehouseDbContext warehouses, SalesDbContext sales, WebBusinessOperations processes,
    IOperationAuthorizer authorizer) : WritePageModel
{
    [BindProperty(SupportsGet = true)] public Guid? WarehouseId { get; set; }
    public IReadOnlyList<WarehouseFacility> Warehouses { get; private set; } = [];
    public WarehouseFacility? Facility { get; private set; }
    public IReadOnlyList<OutboundQueueItem> Shipments { get; private set; } = [];
    public IReadOnlyList<WarehouseWorkItem> Tickets { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> OrderNumbers { get; private set; } = new Dictionary<Guid, string>();
    [BindProperty] public Guid CommandId { get; set; }
    [BindProperty] public Guid ExpectedVersion { get; set; }
    [BindProperty] public bool RequirePicking { get; set; }
    [BindProperty] public bool RequirePacking { get; set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try { await Load(true, ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        try
        {
            if (ModelState.IsValid && await TryWriteAsync(async () =>
                await (await processes.Warehouse(ct)).SetPolicy(CommandId, WarehouseId ?? throw new ArgumentException("Choose a warehouse."),
                    ExpectedVersion, RequirePicking, RequirePacking, ct)))
                return RedirectToPage(new { WarehouseId });
            await Load(false, ct); return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    private async Task Load(bool initialize, CancellationToken ct)
    {
        var candidates = await warehouses.Warehouses.AsNoTracking().OrderBy(w => w.Code).Take(100).ToListAsync(ct);
        var allowed = new List<WarehouseFacility>();
        foreach (var warehouse in candidates)
            if (await authorizer.IsAllowed("ReadWarehouse", warehouse.Id, ct) && await authorizer.IsAllowed("ReadWarehouseWork", warehouse.Id, ct)) allowed.Add(warehouse);
        Warehouses = allowed;
        Facility = Warehouses.SingleOrDefault(w => w.Id == WarehouseId);
        if (Facility is null) return;
        var work = await processes.Warehouse(ct);
        Shipments = await work.OutboundQueue(Facility.Id, ct: ct);
        Tickets = await work.WorkQueue(Facility.Id, ct: ct);
        var ids = Shipments.Select(s => s.OrderId).Distinct().ToArray();
        foreach (var id in ids)
            if (!await authorizer.IsAllowed("ReadOrder", id, ct)) throw new UnauthorizedAccessException();
        OrderNumbers = await sales.SalesOrders.Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number, ct);
        if (initialize)
        { CommandId = Guid.NewGuid(); ExpectedVersion = Facility.Version; RequirePicking = Facility.RequirePicking; RequirePacking = Facility.RequirePacking; }
    }
}
