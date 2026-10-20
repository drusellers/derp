using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Planning.Proposals;

public sealed class IndexModel(PlanningWorkspace workspace, PurchaseProposalOperations proposals, TimeProvider clock) : WritePageModel
{
    [BindProperty(SupportsGet = true), Required] public string ItemNumber { get; set; } = "";
    [BindProperty(SupportsGet = true), Required] public string LocationCode { get; set; } = "";
    [BindProperty(SupportsGet = true)] public DateOnly PlanningDate { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty(SupportsGet = true)] public bool IncludeSuperseded { get; set; }
    [BindProperty] public Guid RefreshCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid ConvertCommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public string? VendorNumber { get; set; }
    [BindProperty] public DateOnly OrderDate { get; set; }
    [BindProperty] public List<SelectionRow> Rows { get; set; } = [];
    public ProposalPlan? Plan { get; private set; }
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
        IActionResult? redirect = null;
        if (ModelState.IsValid) await TryWriteAsync(async () =>
        {
            var item = await workspace.Item(ItemNumber, ct);
            var location = await workspace.Location(LocationCode, ct);
            if (verb is "refresh" or "preview-refresh")
            {
                var request = new ProposalRefresh(RefreshCommandId, item, location, PlanningDate);
                if (verb == "preview-refresh") OperationPreview = await proposals.ExplainRefresh(request, ct);
                else
                {
                    await proposals.Refresh(request, ct);
                    redirect = RedirectToPage(new { ItemNumber, LocationCode, PlanningDate = PlanningDate.ToString("yyyy-MM-dd") });
                }
            }
            else
            {
                var selected = Rows.Where(r => r.Selected).ToArray();
                if (selected.Any(r => r.UnitCost is null)) throw new ArgumentException("Enter an agreed unit cost for every selected proposal (zero must be explicit).");
                var request = new ProposalConversion(ConvertCommandId, item, location, PlanningDate,
                    await workspace.Vendor(VendorNumber ?? "", ct), OrderDate,
                    selected.Select(r => new ProposalSelection(r.ProposalId, r.Version, r.Quantity, r.UnitCost!.Value)).ToArray());
                if (verb == "preview-convert") OperationPreview = await proposals.ExplainConversion(request, ct);
                else redirect = RedirectToPage("/ProcureToPay/Orders/Details", new { id = (await proposals.Convert(request, ct)).PurchaseOrderId });
            }
        });
        if (redirect is not null) return redirect;
        if (!string.IsNullOrWhiteSpace(ItemNumber) && !string.IsNullOrWhiteSpace(LocationCode))
            await TryWriteAsync(async () => await Load(ct, false));
        return Page();
    }
    private async Task Load(CancellationToken ct, bool initialize)
    {
        var item = await workspace.Item(ItemNumber, ct);
        var location = await workspace.Location(LocationCode, ct);
        Plan = await proposals.Preview(item, location, PlanningDate, ct);
        Documents = await proposals.List(item, location, IncludeSuperseded, 50, Offset, ct);
        if (initialize) Rows = Documents.Where(p => p.Remaining > 0).Select(p => new SelectionRow
            { ProposalId = p.Id, Version = p.Version, Quantity = p.Remaining }).ToList();
    }
}
