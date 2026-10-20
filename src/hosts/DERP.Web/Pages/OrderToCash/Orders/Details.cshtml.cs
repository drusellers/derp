using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Sales;
using DERP.OrderToCash;
using DERP.Customers;
using DERP.Inventory;
using DERP.Locations;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Orders;
public sealed class DetailsModel(SalesDbContext db, CustomersDbContext partners, InventoryDbContext items,
    LocationsDbContext locations, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    public SalesOrder Order { get; private set; } = null!;
    public string PartnerName { get; private set; } = "";
    public DERP.PaymentTerms.CreditCheck Credit { get; private set; } = null!;
    public IReadOnlyDictionary<Guid, string> ItemLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyList<OperationPreview> Actions { get; private set; } = [];
    public IReadOnlyList<OrderOperation> History { get; private set; } = [];
    public OrderFlow Flow { get; private set; } = null!;
    public OrderFulfillment Fulfillment { get; private set; } = null!;
    [BindProperty] public CommandInput Input { get; set; } = new();
    public sealed class CommandInput
    {
        public Guid CommandId { get; set; }
        [Required] public string Action { get; set; } = "AddLine";
        [StringLength(50)] public string? ItemNumber { get; set; }
        public int LineNumber { get; set; }
        public decimal Quantity { get; set; } = 1;
        public decimal Price { get; set; }
        [StringLength(50)] public string? LocationCode { get; set; }
        public DateOnly? Date { get; set; }
        public DateOnly? DueDate { get; set; }
        public Guid? PaymentId { get; set; }
        [StringLength(50)] public string? PaymentMethod { get; set; }
        [StringLength(50)] public string? PaymentTermCode { get; set; }
        [StringLength(200)] public string? VendorInvoiceNumber { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        Input = new() { CommandId = Guid.NewGuid(), Date = today };
        return await Load(id, ct) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        Guid Line() => Order.Lines.SingleOrDefault(l => l.LineNumber == Input.LineNumber)?.Id
            ?? throw new ArgumentException("Select an existing order line number.");
        DateOnly Date() => Input.Date is { } date && date != default ? date : throw new ArgumentException("An operation date is required.");
        async Task<Guid> Location()
        {
            var code = DERP.Locations.Location.NormalizeCode(Input.LocationCode ?? "");
            return await locations.Locations.AsNoTracking().Where(l => l.Code == code).Select(l => (Guid?)l.Id).SingleOrDefaultAsync(ct)
                ?? throw new ArgumentException("Location code was not found.");
        }
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the command form.");
            var workflow = await processes.Sales(false, ct);
            switch (Input.Action)
            {
                case "AddLine":
                    var number = Item.NormalizeNumber(Input.ItemNumber ?? "");
                    var itemId = await items.Items.AsNoTracking().Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct)
                        ?? throw new ArgumentException("Item was not found.");
                    await workflow.AddOrderLine(Input.CommandId, id, itemId, Input.Quantity, Input.Price, ct); break;
                case "ChangeLine":
                    await workflow.ChangeOrderLine(Input.CommandId, id, Line(), Input.Quantity, Input.Price, ct); break;
                case "Submit": await workflow.SubmitOrder(Input.CommandId, id, ct); break;
                case "Revise": await workflow.ReviseOrder(Input.CommandId, id, ct); break;
                case "Cancel": await workflow.CancelOrder(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Close": await workflow.CloseOrder(Input.CommandId, id, ct); break;
                case "Schedule":
                    await workflow.ScheduleOrderLine(Input.CommandId, id, Line(), await Location(), Date(), ct); break;
                case "Ship":
                    await workflow.ShipOrder(Input.CommandId, id, Date(),
                        [new ShippingSelection(Line(), await Location(), Input.Quantity)], ct); break;
                case "AssignPayment":
                    await workflow.AssignOrderPayment(Input.CommandId, id, Input.PaymentId ?? throw new ArgumentException("A posted payment UUID is required."),
                        Input.PaymentMethod ?? "", ct); break;
                case "PrepareInvoice":
                    var invoice = await workflow.PrepareInvoice(Input.CommandId, id, Date(),
                        Input.DueDate, ct: ct, paymentTermCode: string.IsNullOrWhiteSpace(Input.PaymentTermCode) ? null : Input.PaymentTermCode);
                    InvoiceId = invoice.Id; break;
                default: throw new ArgumentException("Unknown order action.");
            }
        });
        if (saved) return InvoiceId is { } invoiceId
            ? RedirectToPage("/OrderToCash/Invoices/Details", new { id = invoiceId })
            : RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }

    private Guid? InvoiceId { get; set; }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Order = (await db.SalesOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct))!;
        if (Order is null) return false;
        PartnerName = await partners.Customers.AsNoTracking().Where(p => p.Id == Order.CustomerId).Select(p => p.Name).SingleAsync(ct);
        var ids = Order.Lines.Select(l => l.ItemId).ToArray();
        ItemLabels = await items.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        var workflow = await processes.Sales(false, ct);
        Credit = await workflow.CheckOrderCredit(id, ct);
        Actions = await workflow.OrderActions(id, ct);
        History = await workflow.OrderHistory(id, ct);
        Flow = await workflow.OrderLineage(id, ct);
        Fulfillment = await workflow.Fulfillment(id, ct);
        return true;
    }
}
