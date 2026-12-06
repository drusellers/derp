using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.ProcureToPay;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.ProcureToPay;

public sealed class SupplierItemsModel(PlanningWorkspace workspace, WebBusinessOperations processes,
    DERP.Inventory.InventoryDbContext items, DERP.Vendors.VendorsDbContext vendors) : WritePageModel
{
    [BindProperty(SupportsGet = true)] public string? ItemNumber { get; set; }
    [BindProperty(SupportsGet = true)] public string? VendorNumber { get; set; }
    [BindProperty(SupportsGet = true)] public int Offset { get; set; }
    [BindProperty] public SupplierInput Input { get; set; } = new();
    public IReadOnlyList<SelectListItem> Items { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Vendors { get; private set; } = [];
    public IReadOnlyList<SupplierItemInfo> Rows { get; private set; } = [];
    public sealed class SupplierInput
    {
        [Required] public string ItemNumber { get; set; } = "";
        [Required] public string VendorNumber { get; set; } = "";
        [Range(0, 3650)] public int LeadTimeDays { get; set; }
        [Required] public decimal? UnitPrice { get; set; }
        [Required, StringLength(100)] public string VendorItemNumber { get; set; } = "";
        public bool IsPreferred { get; set; }
        public Guid ExpectedVersion { get; set; }
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        await LoadOptions(ct);
        ModelState.Clear(); // Inquiry does not require the write-only input.
        await TryWriteAsync(async () =>
        {
            await Load(ct);
            Input.ItemNumber = ItemNumber ?? "";
            Input.VendorNumber = VendorNumber ?? "";
            if (!string.IsNullOrWhiteSpace(ItemNumber) && !string.IsNullOrWhiteSpace(VendorNumber)
                && Rows.SingleOrDefault() is { } row)
                Input = new() { ItemNumber = row.ItemNumber, VendorNumber = row.VendorNumber,
                    LeadTimeDays = row.LeadTimeDays, UnitPrice = row.UnitPrice, VendorItemNumber = row.VendorItemNumber,
                    IsPreferred = row.IsPreferred, ExpectedVersion = row.Version };
        });
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await LoadOptions(ct);
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            await (await processes.Purchasing(false, ct)).SetSupplierItem(
                await workspace.Vendor(Input.VendorNumber, ct), await workspace.Item(Input.ItemNumber, ct),
                Input.LeadTimeDays, Input.UnitPrice!.Value, Input.VendorItemNumber, Input.IsPreferred, Input.ExpectedVersion, ct);
        })) return RedirectToPage(new { ItemNumber = Input.ItemNumber, VendorNumber = Input.VendorNumber });
        await TryWriteAsync(() => Load(ct));
        return Page();
    }

    private async Task LoadOptions(CancellationToken ct)
    {
        Items = await items.Items.AsNoTracking().OrderBy(i => i.Number)
            .Select(i => new SelectListItem(i.Number + " · " + i.Name + " / " + i.StockingUnit, i.Number)).ToListAsync(ct);
        Vendors = await vendors.Vendors.AsNoTracking().OrderBy(v => v.Number)
            .Select(v => new SelectListItem(v.Number + " · " + v.Name + (v.IsActive ? "" : " (inactive)"), v.Number)).ToListAsync(ct);
    }

    private async Task Load(CancellationToken ct)
    {
        if (Offset < 0) throw new ArgumentException("Offset must be nonnegative.");
        var workflow = await processes.Purchasing(false, ct);
        if (!string.IsNullOrWhiteSpace(ItemNumber) && !string.IsNullOrWhiteSpace(VendorNumber))
        {
            var row = await workflow.GetSupplierItem(await workspace.Vendor(VendorNumber, ct), await workspace.Item(ItemNumber, ct), ct);
            Rows = row is null ? [] : [row];
        }
        else if (!string.IsNullOrWhiteSpace(ItemNumber))
            Rows = await workflow.SupplierItems(await workspace.Item(ItemNumber, ct), 50, Offset, ct);
        else if (!string.IsNullOrWhiteSpace(VendorNumber))
            Rows = await workflow.VendorItems(await workspace.Vendor(VendorNumber, ct), 50, Offset, ct);
    }
}
