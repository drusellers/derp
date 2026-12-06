using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.OrderToCash;
using DERP.Sales;
using DERP.Stock;
using DERP.Warehouse;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse;

public sealed class FulfillModel(SalesDbContext sales, WarehouseDbContext warehouses, StockDbContext stock,
    InventoryDbContext inventory, WebBusinessOperations processes, IOperationAuthorizer authorizer, TimeProvider clock, IConfiguration configuration) : WritePageModel
{
    public SalesOrder Order { get; private set; } = null!;
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is "ShipOrder" or "AllocateAndShip"
        ? ShipmentFailure.Describe(decision, Order.OrderDate, Input.Date, Order.Status, false, BlockedOperation) : null;
    public IReadOnlyList<FreightCarrier> Carriers => FreightCatalog.Parse(configuration[FreightCatalog.Key]).Where(c => c.IsActive).ToArray();
    public OrderFulfillment Fulfillment { get; private set; } = null!;
    public IReadOnlyList<OutstandingAllocation> Grants { get; private set; } = [];
    public sealed record Candidate(Guid LineId, Guid BinId, Guid WarehouseId, string Line, string Warehouse, string Bin,
        decimal OnHand, decimal Allocated, string Unit);
    public IReadOnlyList<Candidate> Candidates { get; private set; } = [];
    public IReadOnlyDictionary<Guid, string> BinLabels { get; private set; } = new Dictionary<Guid, string>();
    [BindProperty] public InputModel Input { get; set; } = new();
    public sealed class SelectionInput { public Guid LineId { get; set; } public Guid BinId { get; set; } public decimal Quantity { get; set; } }
    public sealed class ReleaseInput { public Guid GrantId { get; set; } public decimal Quantity { get; set; } }
    public sealed class InputModel
    {
        public Guid CommandId { get; set; }
        public DateOnly Date { get; set; }
        [StringLength(30)] public string? Action { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
        [StringLength(50)] public string? CarrierId { get; set; }
        [MaxLength(200)] public List<SelectionInput> Selections { get; set; } = [];
        [MaxLength(200)] public List<ReleaseInput> Releases { get; set; } = [];
    }
    [TempData] public string? Confirmation { get; set; }

    private async Task<bool> Load(Guid id, bool initialize, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadOrder", id, ct)) throw new UnauthorizedAccessException();
        Order = (await sales.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct))!;
        if (Order is null) return false;
        var workflow = await processes.Sales(false, ct);
        Fulfillment = await workflow.Fulfillment(id, ct);
        Grants = await workflow.OrderAllocations(id, ct);
        var itemIds = Order.Lines.Select(l => l.ItemId).ToArray();
        var items = await inventory.Items.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var warehouseIds = Fulfillment.Lines.Where(l => l.Schedule is not null).Select(l => l.Schedule!.WarehouseId).Distinct().ToArray();
        var bins = await warehouses.Bins.AsNoTracking().Where(b => warehouseIds.Contains(b.WarehouseId)).OrderBy(b => b.Code).ThenBy(b => b.Id).Take(200).ToListAsync(ct);
        var facilities = await warehouses.Warehouses.Where(w => warehouseIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, ct);
        var binIds = bins.Select(b => b.Id).ToArray();
        var quantities = await stock.ByBin().Where(q => itemIds.Contains(q.ItemId) && binIds.Contains(q.BinId)).ToListAsync(ct);
        var allocations = await warehouses.OutstandingAllocations().Where(a => itemIds.Contains(a.ItemId) && binIds.Contains(a.BinId))
            .GroupBy(a => new { a.ItemId, a.BinId }).Select(g => new { g.Key.ItemId, g.Key.BinId, Quantity = g.Sum(a => a.Outstanding) }).ToListAsync(ct);
        var candidates = new List<Candidate>();
        foreach (var line in Fulfillment.Lines.Where(l => l.Remaining > 0 && l.Schedule is not null))
        {
            var orderLine = Order.Lines.Single(l => l.Id == line.OrderLineId);
            foreach (var bin in bins.Where(b => b.WarehouseId == line.Schedule!.WarehouseId))
            {
                if (candidates.Count == 200) break;
                foreach (var resource in new[] { orderLine.ItemId, bin.Id, bin.WarehouseId })
                    if (!await authorizer.IsAllowed("ReadStock", resource, ct)) throw new UnauthorizedAccessException();
                var facility = facilities[bin.WarehouseId];
                candidates.Add(new(orderLine.Id, bin.Id, bin.WarehouseId,
                    $"Line {orderLine.LineNumber} · {items[orderLine.ItemId].Number} · {items[orderLine.ItemId].Name}",
                    facility.Code, bin.Code + (bin.IsActive && facility.IsActive ? "" : " (inactive — drain only)"),
                    quantities.SingleOrDefault(q => q.ItemId == orderLine.ItemId && q.BinId == bin.Id)?.Quantity ?? 0,
                    allocations.SingleOrDefault(a => a.ItemId == orderLine.ItemId && a.BinId == bin.Id)?.Quantity ?? 0,
                    items[orderLine.ItemId].StockingUnit));
            }
        }
        Candidates = candidates;
        var grantBinIds = Grants.Select(g => g.BinId).ToArray();
        BinLabels = await (from bin in warehouses.Bins join w in warehouses.Warehouses on bin.WarehouseId equals w.Id
            where grantBinIds.Contains(bin.Id) select new { bin.Id, Label = w.Code + " / " + bin.Code })
            .ToDictionaryAsync(b => b.Id, b => b.Label, ct);
        if (initialize)
            Input = new() { CommandId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime),
                Selections = Candidates.Select(c => new SelectionInput { LineId = c.LineId, BinId = c.BinId }).ToList(),
                Releases = Grants.Take(200).Select(g => new ReleaseInput { GrantId = g.Id }).ToList() };
        return true;
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        try { return await Load(id, true, ct) ? Page() : NotFound(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        try
        {
            if (!await Load(id, false, ct)) return NotFound();
            if (!ModelState.IsValid) return Page();
            var saved = await TryWriteAsync(async () =>
            {
                if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the command form.");
                if (Input.Selections.Any(s => s.Quantity < 0) || Input.Releases.Any(r => r.Quantity < 0))
                    throw new ArgumentException("Enter positive selected quantities; zero leaves a row unchanged.");
                var selected = Input.Selections.Where(s => s.Quantity > 0).Select(s => new ShippingSelection(s.LineId, s.BinId, s.Quantity)).ToArray();
                var workflow = await processes.Sales(false, ct);
                var carrier = string.IsNullOrWhiteSpace(Input.CarrierId) ? null
                    : Carriers.SingleOrDefault(c => c.Id == Input.CarrierId)?.Name ?? throw new ArgumentException("Choose an active freight carrier.");
                switch (Input.Action)
                {
                    case "Allocate": await workflow.AllocateOrderStock(Input.CommandId, id, selected, ct); Confirmation = "Bin stock allocated. Nothing shipped."; break;
                    case "Ship": await workflow.ShipOrder(Input.CommandId, id, Input.Date, selected, ct, carrier); Confirmation = "Allocated quantities shipped. Billing is separate."; break;
                    case "AllocateAndShip": await workflow.AllocateAndShipOrder(Input.CommandId, id, Input.Date, selected, ct, carrier); Confirmation = "Selected bin stock allocated and shipped atomically. Billing is separate."; break;
                    case "Release":
                        await workflow.ReleaseOrderStock(Input.CommandId, id, Input.Releases.Where(r => r.Quantity > 0).Select(r => new AllocationRelease(r.GrantId, r.Quantity)).ToArray(), Input.Reason ?? "", ct);
                        Confirmation = "Allocations released. Physical stock did not change."; break;
                    default: throw new ArgumentException("Choose allocate, ship, allocate and ship, or release.");
                }
            });
            if (saved) return RedirectToPage(new { id });
            await Load(id, false, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
