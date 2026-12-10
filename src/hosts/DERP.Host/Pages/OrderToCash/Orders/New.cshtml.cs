using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Customers;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Orders;
public sealed class NewModel(CustomersDbContext partners, WebBusinessOperations processes, TimeProvider clock) : WritePageModel
{
    [BindProperty] public NewOrderInput Input { get; set; } = new();
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Customers { get; private set; } = [];
    public sealed class NewOrderInput
    {
        public Guid Id { get; set; }
        public Guid CommandId { get; set; }
        [Required, StringLength(50)] public string PartnerNumber { get; set; } = "";
        [Required] public DateOnly? Date { get; set; }
        [StringLength(50)] public string? CustomerPurchaseOrderNumber { get; set; }
    }
    public async Task OnGetAsync(CancellationToken ct)
    {
        Input = new() { Id = Guid.NewGuid(), CommandId = Guid.NewGuid(),
            Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) };
        await LoadCustomers(ct);
    }

    private async Task LoadCustomers(CancellationToken ct)
    {
        Customers = await partners.Customers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Number)
            .Select(c => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(c.Number + " · " + c.Name, c.Number))
            .ToListAsync(ct);
    }
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        await LoadCustomers(ct);
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.Id == Guid.Empty || Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the new-order form.");
            var key = Customer.NormalizeNumber(Input.PartnerNumber);
            var partnerId = await partners.Customers.AsNoTracking().Where(p => p.Number == key)
                .Select(p => (Guid?)p.Id).SingleOrDefaultAsync(ct) ?? throw new ArgumentException("Customer was not found.");
            var workflow = await processes.Sales(false, ct);
            await workflow.CreateOrder(Input.CommandId, Input.Id, partnerId, Input.Date!.Value, Input.CustomerPurchaseOrderNumber, ct);
        });
        return saved ? RedirectToPage("./Details", new { id = Input.Id }) : Page();
    }
}
