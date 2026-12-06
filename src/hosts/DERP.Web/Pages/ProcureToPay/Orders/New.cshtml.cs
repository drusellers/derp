using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Vendors;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Orders;
public sealed class NewModel(VendorsDbContext partners, WebBusinessOperations processes, TimeProvider clock) : WritePageModel
{
    [BindProperty] public NewOrderInput Input { get; set; } = new();
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Vendors { get; private set; } = [];
    public sealed class NewOrderInput
    {
        public Guid Id { get; set; }
        public Guid CommandId { get; set; }
        [Required, StringLength(50)] public string PartnerNumber { get; set; } = "";
        [Required] public DateOnly? Date { get; set; }
    }
    public async Task OnGetAsync(CancellationToken ct)
    {
        Input = new() { Id = Guid.NewGuid(), CommandId = Guid.NewGuid(),
            Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
        await LoadVendors(ct);
    }

    private async Task LoadVendors(CancellationToken ct)
    {
        Vendors = await partners.Vendors.AsNoTracking().Where(v => v.IsActive).OrderBy(v => v.Number)
            .Select(v => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(v.Number + " · " + v.Name, v.Number))
            .ToListAsync(ct);
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await LoadVendors(ct);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.Id == Guid.Empty || Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the new-order form.");
            var key = Vendor.NormalizeNumber(Input.PartnerNumber);
            var partnerId = await partners.Vendors.AsNoTracking().Where(p => p.Number == key)
                .Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Vendor was not found.");
            var workflow = await processes.Purchasing(false, ct);
            await workflow.CreatePurchaseOrder(Input.Id, partnerId, Input.Date!.Value, ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
