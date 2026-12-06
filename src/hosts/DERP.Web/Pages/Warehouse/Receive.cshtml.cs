using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.ProcureToPay;
using DERP.Purchasing;
using DERP.Warehouse;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse;

public sealed class ReceiveModel(PurchasingDbContext purchasing, WarehouseDbContext warehouses,
    InventoryDbContext inventory, WebBusinessOperations processes, IOperationAuthorizer authorizer, TimeProvider clock) : WritePageModel
{
    public PurchaseOrder Order { get; private set; } = null!;
    public PurchaseFlow Flow { get; private set; } = null!;
    public sealed record Candidate(Guid LineId, Guid BinId, string Line, string Warehouse, string Bin, string Unit);
    public IReadOnlyList<Candidate> Candidates { get; private set; } = [];
    [BindProperty] public InputModel Input { get; set; } = new();
    public sealed class SelectionInput { public Guid LineId { get; set; } public Guid BinId { get; set; } public decimal Quantity { get; set; } }
    public sealed class InputModel
    {
        public Guid CommandId { get; set; }
        public DateOnly Date { get; set; }
        [MaxLength(200)] public List<SelectionInput> Selections { get; set; } = [];
    }
    [TempData] public string? Confirmation { get; set; }

    private async Task<bool> Load(Guid id, bool initialize, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadPurchaseOrder", id, ct)) throw new UnauthorizedAccessException();
        Order = (await purchasing.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct))!;
        if (Order is null) return false;
        Flow = await (await processes.Purchasing(false, ct)).OrderLineage(id, ct);
        var lineIds = Order.Lines.Select(l => l.Id).ToArray();
        var itemIds = Order.Lines.Select(l => l.ItemId).ToArray();
        var items = await inventory.Items.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var schedules = await purchasing.LineSchedules.Where(l => lineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var warehouseIds = schedules.Values.Select(l => l.WarehouseId).Distinct().ToArray();
        var bins = await (from bin in warehouses.Bins join w in warehouses.Warehouses on bin.WarehouseId equals w.Id
            where warehouseIds.Contains(w.Id) orderby w.Code, bin.Code
            select new { bin.Id, bin.WarehouseId, Warehouse = w.Code, Bin = bin.Code,
                Active = bin.IsActive && w.IsActive }).Take(200).ToListAsync(ct);
        foreach (var bin in bins)
            if (!await authorizer.IsAllowed("ReadWarehouse", bin.Id, ct)
                || !await authorizer.IsAllowed("ReadWarehouse", bin.WarehouseId, ct)) throw new UnauthorizedAccessException();
        Candidates = (from line in Order.Lines.OrderBy(l => l.LineNumber)
            where Flow.Lines.Single(l => l.OrderLineId == line.Id).Received < line.Quantity && schedules.ContainsKey(line.Id)
            from bin in bins where bin.WarehouseId == schedules[line.Id].WarehouseId
            select new Candidate(line.Id, bin.Id, $"Line {line.LineNumber} · {items[line.ItemId].Number} · {items[line.ItemId].Name}",
                bin.Warehouse, bin.Bin + (bin.Active ? "" : " (inactive)"), items[line.ItemId].StockingUnit)).Take(200).ToArray();
        if (initialize) Input = new() { CommandId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime),
            Selections = Candidates.Select(c => new SelectionInput { LineId = c.LineId, BinId = c.BinId }).ToList() };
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
                if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the receipt form.");
                if (Input.Selections.Any(s => s.Quantity < 0)) throw new ArgumentException("Enter positive received quantities; zero leaves a row unchanged.");
                var selected = Input.Selections.Where(s => s.Quantity > 0).Select(s => new ReceivingSelection(s.LineId, s.BinId, s.Quantity)).ToArray();
                var workflow = await processes.Purchasing(true, ct);
                var receipt = await workflow.ReceivePurchaseOrder(Input.CommandId, id, Input.Date, selected, ct);
                Confirmation = $"Receipt {receipt.Number} posted with one accrual journal. Match the vendor invoice separately.";
            });
            if (saved) return RedirectToPage(new { id });
            await Load(id, false, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
