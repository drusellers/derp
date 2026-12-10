using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Planning;

public sealed class ShortagesModel(PlanningWorkspace workspace, PlanningOperations planning,
    InventoryPlanningInquiry inquiry, BulkProposalRefresh bulk, TimeProvider clock,
    DERP.Sales.SalesDbContext sales, DERP.Purchasing.PurchasingDbContext purchasing, DERP.Vendors.VendorsDbContext vendors)
    : InventoryWorkspaceModel(workspace,inquiry,bulk,clock)
{
    public override bool DefaultExceptions => true;
    public ShortagePreview? Preview { get; private set; }
    public sealed record SourceLink(string Page, Guid Id, string Label);
    private readonly Dictionary<Guid, SourceLink> references = [];
    public SourceLink? Reference(Guid id) => references.GetValueOrDefault(id);
    public override async Task OnGetAsync(CancellationToken ct)
    {
        await base.OnGetAsync(ct);
        if (Inventory is not null && !string.IsNullOrWhiteSpace(ItemNumber) && !string.IsNullOrWhiteSpace(WarehouseCode))
            await TryWriteAsync(async () =>
            {
                Preview = await planning.PreviewShortages(await Workspace.Item(ItemNumber,ct),await Workspace.WarehouseFacility(WarehouseCode,ct),PlanningDate!.Value,ct);
                await LoadReferences(ct);
            });
    }
    private async Task LoadReferences(CancellationToken ct)
    {
        var preview = Preview!;
        references[preview.ItemId] = new("/MasterData/Items/Details",preview.ItemId,preview.ItemNumber);
        references[preview.WarehouseId] = new("/Warehouse/Warehouses/Edit",preview.WarehouseId,WarehouseCode!);
        var orders = preview.Calculation.Demand.Select(d => d.Demand.OrderId)
            .Concat(preview.Issues.Where(i => i.Code is "UnscheduledDemand" or "ClosedOrderHasDemand").Select(i => i.DocumentId)).Distinct().ToArray();
        foreach (var order in await sales.SalesOrders.AsNoTracking().Where(o => orders.Contains(o.Id))
            .Select(o => new { o.Id,o.Number,Lines=o.Lines.Select(l => new { l.Id,l.LineNumber }).ToArray() }).ToListAsync(ct))
        {
            references[order.Id] = new("/OrderToCash/Orders/Details",order.Id,"Sales order " + order.Number);
            foreach (var line in order.Lines) references[line.Id] = new("/OrderToCash/Orders/Details",order.Id,$"{order.Number} · line {line.LineNumber}");
        }
        var poLines = preview.Supply.Where(s => s.Kind == PlanningSupplyKind.PurchaseOrderLine).Select(s => s.SourceId).ToArray();
        var poIds = preview.Issues.Where(i => i.Code is "UnscheduledSupply" or "UnavailableIncomingSupply").Select(i => i.DocumentId).ToArray();
        foreach (var order in await purchasing.PurchaseOrders.AsNoTracking().Where(o => poIds.Contains(o.Id) || o.Lines.Any(l => poLines.Contains(l.Id)))
            .Select(o => new { o.Id,o.Number,Lines=o.Lines.Select(l => new { l.Id,l.LineNumber }).ToArray() }).ToListAsync(ct))
        {
            references[order.Id] = new("/ProcureToPay/Orders/Details",order.Id,"Purchase order " + order.Number);
            foreach (var line in order.Lines) references[line.Id] = new("/ProcureToPay/Orders/Details",order.Id,$"{order.Number} · line {line.LineNumber}");
        }
        var vendorIds = preview.Suppliers.Select(s => s.VendorId).ToArray();
        foreach (var vendor in await vendors.Vendors.AsNoTracking().Where(v => vendorIds.Contains(v.Id)).ToListAsync(ct))
            references[vendor.Id] = new("/MasterData/Vendors/Edit",vendor.Id,vendor.Number + " · " + vendor.Name);
    }
}
