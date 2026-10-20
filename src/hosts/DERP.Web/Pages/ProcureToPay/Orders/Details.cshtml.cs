using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Purchasing;
using DERP.ProcureToPay;
using DERP.Vendors;
using DERP.Inventory;
using DERP.Locations;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Orders;
public sealed class DetailsModel(PurchasingDbContext db, VendorsDbContext partners, InventoryDbContext items,
    LocationsDbContext locations, WebProcesses processes, TimeProvider clock) : WritePageModel
{
    public PurchaseOrder Order { get; private set; } = null!;
    public string PartnerName { get; private set; } = "";
    public DERP.PaymentTerms.CreditCheck Credit { get; private set; } = null!;
    public IReadOnlyDictionary<Guid, string> ItemLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyList<OperationPreview> Actions { get; private set; } = [];
    public IReadOnlyList<PurchaseOperation> History { get; private set; } = [];
    public PurchaseFlow Flow { get; private set; } = null!;
    public IReadOnlyList<PurchaseLineSchedule> Schedules { get; private set; } = [];
    public OperationPreview? SchedulePreview { get; private set; }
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
            var workflow = await processes.Purchasing(Input.Action == "Receive", ct);
            switch (Input.Action)
            {
                case "AddLine":
                    var number = Item.NormalizeNumber(Input.ItemNumber ?? "");
                    var itemId = await items.Items.AsNoTracking().Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct)
                        ?? throw new ArgumentException("Item was not found.");
                    await workflow.AddPurchaseOrderLine(Input.CommandId, id, itemId, Input.Quantity, Input.Price, ct); break;
                case "ChangeLine":
                    await workflow.ChangePurchaseOrderLine(Input.CommandId, id, Line(), Input.Quantity, Input.Price, ct); break;
                case "Submit": await workflow.SubmitPurchaseOrder(Input.CommandId, id, ct); break;
                case "Revise": await workflow.RevisePurchaseOrder(Input.CommandId, id, ct); break;
                case "Cancel": await workflow.CancelPurchaseOrder(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Close": await workflow.ClosePurchaseOrder(Input.CommandId, id, ct); break;
                case "PreviewSchedule":
                    SchedulePreview = await workflow.ExplainPurchaseOrderLineSchedule(id, Line(), await Location(), Date(), ct); break;
                case "Schedule":
                    await workflow.SchedulePurchaseOrderLine(Input.CommandId, id, Line(), await Location(), Date(), ct); break;
                case "Receive":
                    await workflow.ReceivePurchaseOrder(Input.CommandId, id, Date(),
                        [new ReceivingSelection(Line(), await Location(), Input.Quantity)], ct); break;
                case "AssignPayment":
                    await workflow.AssignOrderPayment(Input.CommandId, id, Input.PaymentId ?? throw new ArgumentException("A posted payment UUID is required."),
                        Input.PaymentMethod ?? "", ct); break;
                case "PrepareInvoice":
                    var invoice = await workflow.PrepareVendorInvoice(Input.CommandId, id, Input.VendorInvoiceNumber ?? "", Date(),
                        Input.DueDate, ct: ct, paymentTermCode: string.IsNullOrWhiteSpace(Input.PaymentTermCode) ? null : Input.PaymentTermCode);
                    InvoiceId = invoice.Id; break;
                default: throw new ArgumentException("Unknown order action.");
            }
        });
        if (saved && SchedulePreview is not null) return Page();
        if (saved) return InvoiceId is { } invoiceId
            ? RedirectToPage("/ProcureToPay/Invoices/Details", new { id = invoiceId })
            : RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }

    private Guid? InvoiceId { get; set; }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Order = (await db.PurchaseOrders.AsNoTracking().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, ct))!;
        if (Order is null) return false;
        PartnerName = await partners.Vendors.AsNoTracking().Where(p => p.Id == Order.VendorId).Select(p => p.Name).SingleAsync(ct);
        var ids = Order.Lines.Select(l => l.ItemId).ToArray();
        ItemLabels = await items.Items.AsNoTracking().Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        var workflow = await processes.Purchasing(false, ct);
        Credit = await workflow.CheckOrderCredit(id, ct);
        Actions = await workflow.OrderActions(id, ct);
        History = await workflow.OrderHistory(id, ct);
        Flow = await workflow.OrderLineage(id, ct);
        var lineIds = Order.Lines.Select(l => l.Id).ToArray();
        Schedules = await db.LineSchedules.AsNoTracking().Where(s => lineIds.Contains(s.PurchaseOrderLineId)).ToListAsync(ct);
        return true;
    }
}
