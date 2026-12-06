using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Warehouse;
using DERP.WarehouseManagement;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Outbound;

public sealed class DetailsModel(WebBusinessOperations processes, SalesDbContext sales, WarehouseDbContext warehouses,
    IOperationAuthorizer authorizer, TimeProvider clock) : WritePageModel
{
    public WarehouseExecutionDetail Detail { get; private set; } = null!;
    public OutboundShipment Shipment => Detail.Shipment;
    public string OrderNumber { get; private set; } = "";
    public string WarehouseCode { get; private set; } = "";
    public IReadOnlyDictionary<Guid, string> BinLabels { get; private set; } = new Dictionary<Guid, string>();
    [BindProperty(SupportsGet = true)] public bool PackingSlip { get; set; }
    [BindProperty] public InputModel Input { get; set; } = new();
    public sealed class InputModel
    {
        public Guid CommandId { get; set; }
        public Guid ExpectedVersion { get; set; }
        public Guid NewCartonId { get; set; }
        [StringLength(50)] public string Action { get; set; } = "";
        [StringLength(200)] public string Worker { get; set; } = "";
        public Guid LineId { get; set; }
        public Guid GrantId { get; set; }
        public PickConfirmationKind Kind { get; set; }
        public decimal Quantity { get; set; }
        public DateOnly Date { get; set; }
        [StringLength(500)] public string Reason { get; set; } = "";
        [StringLength(100)] public string CartonLabel { get; set; } = "";
        public Guid CartonId { get; set; }
    }
    public string ReservationLabel(OutstandingAllocation grant) =>
        $"{Shipment.Lines.First(l => l.OrderLineId == grant.OrderLineId && l.ItemId == grant.ItemId).ItemNumber} · {BinLabels[grant.BinId]} · {grant.Outstanding:0.####} reserved";
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        try { await Load(id, true, ct); return Page(); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        try
        {
            var work = await processes.Warehouse(ct);
            if (ModelState.IsValid && await TryWriteAsync(async () =>
            {
                _ = Input.Action switch
                {
                    "Release" => await work.Release(Input.CommandId, id, Input.ExpectedVersion, ct),
                    "Claim" => await work.Claim(Input.CommandId, id, Input.ExpectedVersion, ct),
                    "Assign" => await work.Assign(Input.CommandId, id, Input.ExpectedVersion, Input.Worker, ct),
                    "Start" => await work.Start(Input.CommandId, id, Input.ExpectedVersion, ct),
                    "Confirm" => await work.ConfirmPick(Input.CommandId, id, Input.ExpectedVersion, Input.LineId, Input.GrantId, Input.Kind, Input.Quantity, Input.Date, Input.Reason, ct),
                    "AddCarton" => await work.AddCarton(Input.CommandId, id, Input.ExpectedVersion, Input.NewCartonId, Input.CartonLabel, ct),
                    "Pack" => await work.Pack(Input.CommandId, id, Input.ExpectedVersion, Input.CartonId, Input.LineId, Input.Quantity, ct),
                    "CloseCarton" => await work.CloseCarton(Input.CommandId, id, Input.ExpectedVersion, Input.CartonId, true, ct),
                    "OpenCarton" => await work.CloseCarton(Input.CommandId, id, Input.ExpectedVersion, Input.CartonId, false, ct),
                    "Ready" => await work.Ready(Input.CommandId, id, Input.ExpectedVersion, ct),
                    "Reopen" => await work.Reopen(Input.CommandId, id, Input.ExpectedVersion, ct),
                    "Cancel" => await work.Cancel(Input.CommandId, id, Input.ExpectedVersion, Input.Reason, ct),
                    "Dispatch" => await work.Dispatch(Input.CommandId, id, Input.ExpectedVersion, Input.Date, ct: ct),
                    _ => throw new ArgumentException("Choose a warehouse operation.")
                };
            })) return RedirectToPage(new { id });
            await Load(id, false, ct); return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
    private async Task Load(Guid id, bool initialize, CancellationToken ct)
    {
        Detail = await (await processes.Warehouse(ct)).Inspect(id, ct);
        if (!await authorizer.IsAllowed("ReadOrder", Shipment.OrderId, ct)) throw new UnauthorizedAccessException();
        OrderNumber = await sales.SalesOrders.Where(o => o.Id == Shipment.OrderId).Select(o => o.Number).SingleAsync(ct);
        if (!await authorizer.IsAllowed("ReadWarehouse", Shipment.WarehouseId, ct)) throw new UnauthorizedAccessException();
        WarehouseCode = await warehouses.Warehouses.Where(w => w.Id == Shipment.WarehouseId).Select(w => w.Code).SingleAsync(ct);
        var ids = Shipment.Lines.Select(l => l.SourceBinId).Concat(Detail.Allocations.Select(g => g.BinId))
            .Concat(Shipment.StagingBinId is { } staging ? new[] { staging } : []).Distinct().ToArray();
        foreach (var bin in ids) if (!await authorizer.IsAllowed("ReadWarehouse", bin, ct)) throw new UnauthorizedAccessException();
        BinLabels = await warehouses.Bins.Where(b => ids.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.Code, ct);
        if (initialize) Input = new() { CommandId = Guid.NewGuid(), ExpectedVersion = Shipment.Version,
            NewCartonId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
    }
}
