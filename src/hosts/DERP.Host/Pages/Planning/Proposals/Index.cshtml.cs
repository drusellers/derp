using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Planning.Proposals;

public sealed class IndexModel(PlanningWorkspace workspace, PurchaseProposalOperations proposals, TimeProvider clock,
    DERP.Inventory.InventoryDbContext items, DERP.Warehouse.WarehouseDbContext warehouses,
    DERP.Vendors.VendorsDbContext vendors, DERP.Sales.SalesDbContext sales,
    DERP.Purchasing.PurchasingDbContext purchasing) : WritePageModel
{
    [BindProperty(SupportsGet = true), Required] public string ItemNumber { get; set; } = "";
    [BindProperty(SupportsGet = true), Required] public string WarehouseCode { get; set; } = "";
    [BindProperty(SupportsGet = true)] public DateOnly PlanningDate { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty(SupportsGet = true)] public bool IncludeSuperseded { get; set; }
    [BindProperty] public Guid RefreshCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid ConvertCommandId { get; set; } = Guid.NewGuid();
    [BindProperty(SupportsGet = true)] public string? VendorNumber { get; set; }
    [BindProperty] public DateOnly OrderDate { get; set; }
    [BindProperty] public List<SelectionRow> Rows { get; set; } = [];
    public IReadOnlyList<SelectListItem> Items { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Warehouses { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Vendors { get; private set; } = [];
    public ProposalPlan? Plan { get; private set; }
    public IReadOnlyDictionary<Guid, string> SupplierLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, string> SupplierNumbers { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<string, decimal> SupplierPrices { get; private set; } = new Dictionary<string, decimal>();
    private readonly Dictionary<Guid, RecordLink> references = [];
    public sealed record RecordLink(string Page, Guid Id, string Label);
    public RecordLink? Reference(Guid sourceId) => references.GetValueOrDefault(sourceId);
    public static string IssueTitle(string code) => code switch
    {
        "UnscheduledDemand" => "Sales demand needs a schedule",
        "ClosedOrderHasDemand" => "Closed sales order has unshipped demand",
        "UnscheduledSupply" => "Incoming purchase order needs a schedule",
        "UnavailableIncomingSupply" => "Incoming supply is unavailable",
        "UnresolvedDraftIntent" => "Converted draft needs review",
        "NoEligibleSupplier" => "No eligible vendor",
        "ExcessBuyingIntent" => "Supply exceeds current demand",
        _ => code
    };
    public OperationPreview? OperationPreview { get; private set; }
    public IReadOnlyList<PurchaseProposal> Documents { get; private set; } = [];
    public sealed class SelectionRow
    {
        public bool Selected { get; set; }
        public Guid ProposalId { get; set; }
        public Guid Version { get; set; }
        public decimal Quantity { get; set; }
        public decimal? UnitCost { get; set; }
    }
    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadOptions(ct);
        if (PlanningDate == default) PlanningDate = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        OrderDate = PlanningDate;
        if (!Request.Query.ContainsKey(nameof(ItemNumber))) { ModelState.Clear(); return; }
        if (ModelState.IsValid) await TryWriteAsync(async () => await Load(ct, true));
    }
    public Task<IActionResult> OnPostRefreshAsync(CancellationToken ct) => Handle("refresh", ct);
    public Task<IActionResult> OnPostPreviewRefreshAsync(CancellationToken ct) => Handle("preview-refresh", ct);
    public Task<IActionResult> OnPostConvertAsync(CancellationToken ct) => Handle("convert", ct);
    public Task<IActionResult> OnPostPreviewConvertAsync(CancellationToken ct) => Handle("preview-convert", ct);
    private async Task<IActionResult> Handle(string verb, CancellationToken ct)
    {
        await LoadOptions(ct);
        IActionResult? redirect = null;
        if (ModelState.IsValid) await TryWriteAsync(async () =>
        {
            var item = await workspace.Item(ItemNumber, ct);
            var warehouse = await workspace.WarehouseFacility(WarehouseCode, ct);
            if (verb is "refresh" or "preview-refresh")
            {
                var request = new ProposalRefresh(RefreshCommandId, item, warehouse, PlanningDate);
                if (verb == "preview-refresh") OperationPreview = await proposals.ExplainRefresh(request, ct);
                else
                {
                    await proposals.Refresh(request, ct);
                    redirect = RedirectToPage(new { ItemNumber, WarehouseCode, PlanningDate = PlanningDate.ToString("yyyy-MM-dd") });
                }
            }
            else
            {
                var selected = Rows.Where(r => r.Selected).ToArray();
                if (selected.Any(r => r.UnitCost is null)) throw new ArgumentException("Enter an agreed unit cost for every selected proposal (zero must be explicit).");
                var request = new ProposalConversion(ConvertCommandId, item, warehouse, PlanningDate,
                    await workspace.Vendor(VendorNumber ?? "", ct), OrderDate,
                    selected.Select(r => new ProposalSelection(r.ProposalId, r.Version, r.Quantity, r.UnitCost!.Value)).ToArray());
                if (verb == "preview-convert") OperationPreview = await proposals.ExplainConversion(request, ct);
                else redirect = RedirectToPage("/ProcureToPay/Orders/Details", new { id = (await proposals.Convert(request, ct)).PurchaseOrderId });
            }
        });
        if (redirect is not null) return redirect;
        if (!string.IsNullOrWhiteSpace(ItemNumber) && !string.IsNullOrWhiteSpace(WarehouseCode))
            await TryWriteAsync(async () => await Load(ct, false));
        return Page();
    }
    private async Task LoadReferences(CancellationToken ct)
    {
        var plan = Plan!;
        references.Clear();
        references[plan.Snapshot.ItemId] = new("/MasterData/Items/Details", plan.Snapshot.ItemId, "Item " + plan.Snapshot.ItemNumber);
        var salesIds = plan.Snapshot.Issues.Where(i => i.Code is "UnscheduledDemand" or "ClosedOrderHasDemand")
            .Select(i => i.DocumentId).Distinct().ToArray();
        foreach (var order in await sales.SalesOrders.AsNoTracking().Where(o => salesIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number }).ToListAsync(ct))
            references[order.Id] = new("/OrderToCash/Orders/Details", order.Id, "Sales order " + order.Number);

        var purchaseIds = plan.Snapshot.Issues.Where(i => i.Code is "UnscheduledSupply" or "UnavailableIncomingSupply" or "UnresolvedDraftIntent")
            .Select(i => i.DocumentId).Distinct().ToArray();
        var exceptionLineIds = plan.Exceptions.Select(e => e.SourceId).Distinct().ToArray();
        foreach (var order in await purchasing.PurchaseOrders.AsNoTracking()
            .Where(o => purchaseIds.Contains(o.Id) || o.Lines.Any(l => exceptionLineIds.Contains(l.Id)))
            .Select(o => new { o.Id, o.Number, LineIds = o.Lines.Where(l => exceptionLineIds.Contains(l.Id)).Select(l => l.Id).ToArray() })
            .ToListAsync(ct))
        {
            var link = new RecordLink("/ProcureToPay/Orders/Details", order.Id, "Purchase order " + order.Number);
            references[order.Id] = link;
            foreach (var lineId in order.LineIds) references[lineId] = link;
        }
        var supplierIds = plan.Snapshot.Suppliers.Select(s => s.VendorId).ToArray();
        var supplierVendors = await vendors.Vendors.AsNoTracking().Where(v => supplierIds.Contains(v.Id))
            .Select(v => new { v.Id, v.Number, v.Name }).ToListAsync(ct);
        SupplierLabels = supplierVendors.ToDictionary(v => v.Id, v => v.Number + " · " + v.Name);
        SupplierNumbers = supplierVendors.ToDictionary(v => v.Id, v => v.Number);
        SupplierPrices = plan.Snapshot.Suppliers.ToDictionary(s => SupplierNumbers[s.VendorId], s => s.UnitPrice);
    }
    private async Task LoadOptions(CancellationToken ct)
    {
        Items = await items.Items.AsNoTracking().OrderBy(i => i.Number)
            .Select(i => new SelectListItem(i.Number + " · " + i.Name, i.Number)).ToListAsync(ct);
        Warehouses = await warehouses.Warehouses.AsNoTracking().OrderBy(l => l.Code)
            .Select(l => new SelectListItem(l.Code + " · " + l.Name + (l.IsActive ? "" : " (inactive)"), l.Code)).ToListAsync(ct);
        Vendors = await vendors.Vendors.AsNoTracking().OrderBy(v => v.Number)
            .Select(v => new SelectListItem(v.Number + " · " + v.Name + (v.IsActive ? "" : " (inactive)"), v.Number)).ToListAsync(ct);
    }
    private async Task Load(CancellationToken ct, bool initialize)
    {
        var item = await workspace.Item(ItemNumber, ct);
        var warehouse = await workspace.WarehouseFacility(WarehouseCode, ct);
        Plan = await proposals.Preview(item, warehouse, PlanningDate, ct);
        await LoadReferences(ct);
        Documents = await proposals.List(item, warehouse, IncludeSuperseded, 50, Offset, ct);
        Vendors = Vendors.Where(v => SupplierNumbers.Values.Contains(v.Value)).ToArray();
        if (initialize)
        {
            if (!Request.Query.ContainsKey(nameof(VendorNumber)))
            {
                var preferred = Plan.Snapshot.Suppliers.SingleOrDefault(s => s.IsPreferred);
                if (preferred is not null) VendorNumber = SupplierNumbers[preferred.VendorId];
            }
            var supplier = Plan.Snapshot.Suppliers.SingleOrDefault(s =>
                SupplierNumbers[s.VendorId] == VendorNumber);
            Rows = Documents.Where(p => p.Remaining > 0).Select(p => new SelectionRow
                { ProposalId = p.Id, Version = p.Version, Quantity = p.Remaining, UnitCost = supplier?.UnitPrice }).ToList();
        }
    }
}
