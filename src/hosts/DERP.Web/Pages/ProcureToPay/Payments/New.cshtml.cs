using System.ComponentModel.DataAnnotations;
using DERP.Vendors;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Payments;
public sealed class NewModel(VendorsDbContext partners, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    [BindProperty] public FundInput Input { get; set; } = new();
    public sealed class FundInput
    {
        public Guid Id { get; set; }
        [Required, StringLength(50)] public string PartnerNumber { get; set; } = "";
        [Required] public DateOnly? Date { get; set; }
        public decimal Amount { get; set; }
        [Required, StringLength(200)] public string Reference { get; set; } = "";
    }
    public void OnGet() => Input = new() { Id = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.Id == Guid.Empty) throw new ArgumentException("Reload the new document form.");
            var key = Vendor.NormalizeNumber(Input.PartnerNumber);
            var partnerId = await partners.Vendors.AsNoTracking().Where(p => p.Number == key)
                .Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Vendor was not found.");
            var workflow = await processes.Purchasing(false, ct);
            await workflow.RecordVendorPayment(Input.Id, partnerId, Input.Date!.Value, Input.Amount, Input.Reference, ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
