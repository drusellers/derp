using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages;

public abstract class InventoryWorkspaceModel(PlanningWorkspace workspace, InventoryPlanningInquiry inquiry,
    BulkProposalRefresh bulk, TimeProvider clock) : WritePageModel
{
    [BindProperty(SupportsGet = true)] public string? ItemNumber { get; set; }
    [BindProperty(SupportsGet = true)] public string? WarehouseCode { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? PlanningDate { get; set; }
    [BindProperty(SupportsGet = true)] public bool ExceptionsOnly { get; set; }
    [BindProperty(SupportsGet = true)] public bool ShowAll { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty(SupportsGet = true)] public int UnassignedOffset { get; set; }
    [BindProperty] public List<RefreshSelection> Selections { get; set; } = [];
    public IReadOnlyList<PlanningLookupOption> ItemOptions { get; private set; } = [];
    public IReadOnlyList<PlanningLookupOption> WarehouseOptions { get; private set; } = [];
    public bool ExpandFilterOptions => PlanningDate != DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime)
        || ModelState[nameof(PlanningDate)]?.Errors.Count > 0;
    public InventoryPlanningResult? Inventory { get; private set; }
    public BulkRefreshResult? BulkResult { get; private set; }
    public bool IsPreview { get; private set; }
    public bool HasManifest { get; private set; }
    protected PlanningWorkspace Workspace => workspace;
    public virtual bool DefaultExceptions => false;
    public string WorkspacePage => DefaultExceptions ? "/Planning/Shortages" : "/Inventory/Index";
    public sealed class RefreshSelection
    {
        public bool Selected { get; set; }
        public Guid CommandId { get; set; }
        public Guid ItemId { get; set; }
        public Guid WarehouseId { get; set; }
        public DateOnly PlanningDate { get; set; }
        public ProposalRefresh Request() => new(CommandId,ItemId,WarehouseId,PlanningDate);
    }
    public virtual async Task OnGetAsync(CancellationToken ct)
    {
        if (!Request.Query.ContainsKey(nameof(ExceptionsOnly))) ExceptionsOnly = DefaultExceptions;
        PlanningDate ??= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        Response.Headers.CacheControl = "no-store";
        await LoadOptions(ct);
        if (ModelState.IsValid) await TryWriteAsync(async () => await Load(ct));
        if (Inventory is not null)
            Selections = Inventory.Rows.Select(r => new RefreshSelection { CommandId=Guid.NewGuid(),ItemId=r.ItemId,
                WarehouseId=r.WarehouseId,PlanningDate=PlanningDate.Value }).ToList();
    }
    public async Task<IActionResult> OnGetLookupAsync(string kind, string? query, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        try { return new JsonResult(await workspace.Suggestions(kind, query, ct)); }
        catch (ArgumentException ex) { return BadRequest(new { error = ex.Message }); }
    }
    private async Task LoadOptions(CancellationToken ct)
    {
        ItemOptions = ItemNumber?.Length > 200 ? [] : await workspace.Suggestions("items", ItemNumber, ct);
        WarehouseOptions = WarehouseCode?.Length > 200 ? [] : await workspace.Suggestions("warehouses", WarehouseCode, ct);
    }
    protected async Task Load(CancellationToken ct)
    {
        if (DefaultExceptions) ShowAll = false;
        try
        {
            Inventory = await inquiry.Read(new(
                string.IsNullOrWhiteSpace(ItemNumber) ? null : await workspace.Item(ItemNumber,ct),
                string.IsNullOrWhiteSpace(WarehouseCode) ? null : await workspace.WarehouseFacility(WarehouseCode,ct),
                PlanningDate ?? default,ExceptionsOnly,ShowAll,50,Offset,UnassignedOffset),ct);
        }
        catch (UnauthorizedAccessException)
        {
            Inventory = null; Response.StatusCode=403;
            ModelState.AddModelError("","Planning access denied; no partial inquiry is returned.");
        }
    }
    public Task<IActionResult> OnPostPreviewRefreshAsync(CancellationToken ct) => Refresh(true,ct);
    public Task<IActionResult> OnPostRefreshAsync(CancellationToken ct) => Refresh(false,ct);
    private async Task<IActionResult> Refresh(bool preview, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        HasManifest = true; IsPreview = preview;
        var valid = ModelState.IsValid;
        Selections = Selections.Where(s => s.Selected).ToList();
        // Re-index bound fields after selection so hidden manifests cannot be rebound to old row indexes.
        ModelState.Clear();
        var requests = Selections.Select(s => s.Request()).ToArray();
        try
        {
            if (!valid) throw new ArgumentException("The submitted selection was malformed. Reload inventory before selecting again.");
            BulkProposalRefresh.Validate(requests);
            BulkResult = await bulk.Run(requests,preview,ct);
        }
        catch (BulkRefreshInterruptedException ex)
        {
            BulkResult = ex.Partial; Response.StatusCode=500;
            ModelState.AddModelError("",ex.Message);
        }
        catch (ArgumentException ex) { ModelState.AddModelError("",ex.Message); }
        // Keep the exact manifest even if its original page no longer matches current exceptions.
        if (!ct.IsCancellationRequested) await TryWriteAsync(async () => { await LoadOptions(ct); await Load(ct); });
        return Page();
    }
    public string PageUrl(int offset, int unassignedOffset) => Url.Page(WorkspacePage,new { ItemNumber,WarehouseCode,
        PlanningDate=PlanningDate?.ToString("yyyy-MM-dd"),ExceptionsOnly,ShowAll,Offset=offset,UnassignedOffset=unassignedOffset })!;
    public string PivotUrl(string? item, string? warehouse) => Url.Page(WorkspacePage,new { ItemNumber=item,WarehouseCode=warehouse,
        PlanningDate=PlanningDate?.ToString("yyyy-MM-dd"),ExceptionsOnly,ShowAll })!;
}
