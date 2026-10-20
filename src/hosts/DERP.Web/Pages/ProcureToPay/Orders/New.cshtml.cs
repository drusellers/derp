using System.ComponentModel.DataAnnotations;
using DERP.Vendors;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Orders;
public sealed class NewModel(VendorsDbContext partners, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    [BindProperty] public NewOrderInput Input { get; set; } = new();
    public sealed class NewOrderInput
    {
        public Guid Id { get; set; }
        public Guid CommandId { get; set; }
        [Required, StringLength(50)] public string PartnerNumber { get; set; } = "";
        [Required] public DateOnly? Date { get; set; }
    }
    public void OnGet() => Input = new() { Id = Guid.NewGuid(), CommandId = Guid.NewGuid(),
        Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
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
