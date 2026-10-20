using System.ComponentModel.DataAnnotations;
using DERP.Customers;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Receipts;
public sealed class NewModel(CustomersDbContext partners, WebProcesses processes, TimeProvider clock) : WritePageModel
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
            var key = Customer.NormalizeNumber(Input.PartnerNumber);
            var partnerId = await partners.Customers.AsNoTracking().Where(p => p.Number == key)
                .Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Customer was not found.");
            var workflow = await processes.Sales(false, ct);
            await workflow.RecordReceipt(Input.Id, partnerId, Input.Date!.Value, Input.Amount, Input.Reference, ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
