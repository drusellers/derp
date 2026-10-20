using System.ComponentModel.DataAnnotations;
using DERP.ProcureToPay;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.ProcureToPay;

public sealed class SupplierItemsModel(PlanningWorkspace workspace, WebProcesses processes) : WritePageModel
{
    [BindProperty(SupportsGet = true)] public string ItemNumber { get; set; } = "";
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty] public SupplierInput Input { get; set; } = new();
    public IReadOnlyList<SupplierItemInfo> Rows { get; private set; } = [];
    public sealed class SupplierInput
    {
        [Required] public string VendorNumber { get; set; } = "";
        [Range(0, 3650)] public int LeadTimeDays { get; set; }
    }
    public async Task OnGetAsync(CancellationToken ct)
    {
        ModelState.Clear(); // The write-only input is not required for inquiry.
        if (!string.IsNullOrWhiteSpace(ItemNumber)) await TryWriteAsync(() => Load(ct));
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(ItemNumber)) ModelState.AddModelError(nameof(ItemNumber), "Item number is required.");
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            await (await processes.Purchasing(false, ct)).SetSupplierItem(
                await workspace.Vendor(Input.VendorNumber, ct), await workspace.Item(ItemNumber, ct), Input.LeadTimeDays, ct);
        })) return RedirectToPage(new { ItemNumber });
        if (!string.IsNullOrWhiteSpace(ItemNumber)) await TryWriteAsync(() => Load(ct));
        return Page();
    }
    private async Task Load(CancellationToken ct)
    {
        if (Offset < 0) throw new ArgumentException("Offset must be nonnegative.");
        Rows = await (await processes.Purchasing(false, ct)).SupplierItems(await workspace.Item(ItemNumber, ct), 50, Offset, ct);
    }
}
