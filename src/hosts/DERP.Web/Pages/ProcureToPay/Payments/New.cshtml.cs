using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Vendors;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Payments;
public sealed class NewModel(VendorsDbContext partners, DERP.Purchasing.PurchasingDbContext orders, WebBusinessOperations processes, TimeProvider clock) : WritePageModel
{
    [BindProperty] public FundInput Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public Guid? SourceOrderId { get; set; }
    public sealed class FundInput
    {
        public Guid Id { get; set; }
        [Required, StringLength(50)] public string PartnerNumber { get; set; } = "";
        [Required] public DateOnly? Date { get; set; }
        public decimal Amount { get; set; }
        [Required, StringLength(200)] public string Reference { get; set; } = "";
    }
    public async Task<IActionResult> OnGetAsync(Guid? sourceOrderId, CancellationToken ct)
    {
        Input = new() { Id = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
        if (sourceOrderId is { } orderId)
        {
            var order = await orders.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId, ct);
            if (order is null) return NotFound();
            var workflow = await processes.Purchasing(false, ct);
            var credit = await workflow.CheckOrderCredit(orderId, ct);
            Input.PartnerNumber = await partners.Vendors.AsNoTracking().Where(v => v.Id == order.VendorId)
                .Select(v => v.Number).SingleAsync(ct);
            Input.Amount = Math.Max(0, credit.OrderTotal - credit.Funded);
            Input.Reference = $"PO {order.Number}";
        }
        return Page();
    }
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
            await workflow.RecordVendorPayment(Input.Id, partnerId, Input.Date!.Value, Input.Amount, Input.Reference, SourceOrderId, ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
