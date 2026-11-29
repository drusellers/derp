using DERP.Planning;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Planning.Proposals;

public sealed class DetailsModel(PurchaseProposalOperations proposals,
    DERP.Inventory.InventoryDbContext items, DERP.Warehouse.WarehouseDbContext warehouses,
    DERP.Sales.SalesDbContext sales, DERP.Purchasing.PurchasingDbContext purchasing) : WritePageModel
{
    public ProposalDetail? Detail { get; private set; }
    public string? ItemNumber { get; private set; }
    public string? ItemLabel { get; private set; }
    public string? WarehouseCode { get; private set; }
    public string? WarehouseLabel { get; private set; }
    public IReadOnlyDictionary<Guid, string> SalesNumbers { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, int> SalesLines { get; private set; } = new Dictionary<Guid, int>();
    public IReadOnlyDictionary<Guid, string> PurchaseNumbers { get; private set; } = new Dictionary<Guid, string>();
    public static string Quantity(decimal value) => value.ToString("0.####");
    public static string OperationLabel(string verb) => verb switch
    {
        "RefreshPurchaseProposals" => "Refresh recommendations",
        "ConvertPurchaseProposals" => "Create draft purchase order",
        _ => verb
    };
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        await TryWriteAsync(async () =>
        {
            // Resolve labels only after the operation boundary authorizes the retained evidence.
            Detail = await proposals.Detail(id, ct);
            var p = Detail.Proposal;
            var item = await items.Items.AsNoTracking().Where(i => i.Id == p.ItemId)
                .Select(i => new { i.Number, i.Name }).SingleOrDefaultAsync(ct);
            ItemNumber = item?.Number;
            ItemLabel = item is null ? null : item.Number + " · " + item.Name;
            var warehouse = await warehouses.Warehouses.AsNoTracking().Where(l => l.Id == p.WarehouseId)
                .Select(l => new { l.Code, l.Name }).SingleOrDefaultAsync(ct);
            WarehouseCode = warehouse?.Code;
            WarehouseLabel = warehouse is null ? null : warehouse.Code + " · " + warehouse.Name;
            var salesIds = p.Coverage().Select(c => c.OrderId).Distinct().ToArray();
            var orders = await sales.SalesOrders.AsNoTracking().Where(o => salesIds.Contains(o.Id))
                .Select(o => new { o.Id, o.Number, Lines = o.Lines.Select(l => new { l.Id, l.LineNumber }).ToArray() }).ToListAsync(ct);
            SalesNumbers = orders.ToDictionary(o => o.Id, o => o.Number);
            SalesLines = orders.SelectMany(o => o.Lines).ToDictionary(l => l.Id, l => l.LineNumber);
            var purchaseIds = Detail.Allocations.Select(a => a.PurchaseOrderId).Distinct().ToArray();
            PurchaseNumbers = await purchasing.PurchaseOrders.AsNoTracking().Where(o => purchaseIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, o => o.Number, ct);
        });
        return Page();
    }
}
