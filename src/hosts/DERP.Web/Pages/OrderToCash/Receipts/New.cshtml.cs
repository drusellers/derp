using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Customers;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Receipts;
public sealed class NewModel(CustomersDbContext partners, DERP.Sales.SalesDbContext orders, WebBusinessOperations processes, TimeProvider clock) : WritePageModel
{
    [BindProperty] public FundInput Input { get; set; } = new();
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Customers { get; private set; } = [];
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
            var order = await orders.SalesOrders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == orderId, ct);
            if (order is null) return NotFound();
            var workflow = await processes.Sales(false, ct);
            var credit = await workflow.CheckOrderCredit(orderId, ct);
            Input.PartnerNumber = await partners.Customers.AsNoTracking().Where(c => c.Id == order.CustomerId)
                .Select(c => c.Number).SingleAsync(ct);
            Input.Amount = Math.Max(0, credit.OrderTotal - credit.Funded);
            Input.Reference = $"SO {order.Number}";
        }
        await LoadCustomers(ct);
        return Page();
    }

    private async Task LoadCustomers(CancellationToken ct)
    {
        Customers = await partners.Customers.AsNoTracking().OrderBy(c => c.Number)
            .Select(c => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(c.Number + " · " + c.Name, c.Number))
            .ToListAsync(ct);
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await LoadCustomers(ct);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.Id == Guid.Empty) throw new ArgumentException("Reload the new document form.");
            var key = Customer.NormalizeNumber(Input.PartnerNumber);
            var partnerId = await partners.Customers.AsNoTracking().Where(p => p.Number == key)
                .Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Customer was not found.");
            var workflow = await processes.Sales(false, ct);
            await workflow.RecordReceipt(Input.Id, partnerId, Input.Date!.Value, Input.Amount, Input.Reference, SourceOrderId, ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
