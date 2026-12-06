using DERP.Web.Operations;
using System.ComponentModel.DataAnnotations;
using DERP.Receivables;
using DERP.Sales;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Invoices;
public sealed record ApplicationRow(Guid ReceiptId, string ReceiptNumber, DateOnly Date, decimal Amount);
public sealed class DetailsModel(ReceivablesDbContext db, SalesDbContext sales, WebBusinessOperations processes, TimeProvider clock) : WritePageModel
{
    public override OperationFailure? Failure => BlockedDecision is { } decision && BlockedOperation is { } operation
        ? OrderFinanceFailure.Describe(operation, decision) : null;
    public Invoice Invoice { get; private set; } = null!;
    public string? SourceOrderNumber { get; private set; }
    public IReadOnlyDictionary<Guid, string> TaxLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyList<ApplicationRow> Applications { get; private set; } = [];
    public IReadOnlyList<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem> Receipts { get; private set; } = [];
    public decimal Remaining => Invoice.Total - Applications.Sum(a => a.Amount);
    [BindProperty] public InvoiceInput Input { get; set; } = new();
    public static IReadOnlyList<OperationForm> OperationForms { get; } =
    [
        new("Post", "Post invoice", "Record the invoice in accounting", "Turn a draft bill into a posted receivable: the amount the customer owes. Posting creates the invoice’s general-ledger (GL) journal atomically, including revenue, freight and tax where applicable. It does not move stock or collect cash. Posted invoices cannot be edited.", "The invoice is now an amount owed by the customer, not proof of payment. Record and post a customer receipt if needed, then apply it to this invoice."),
        new("Cancel", "Cancel draft invoice", "Discard an unposted bill, keeping history", "Cancel an unposted draft and release its reserved quantities. Posted invoices cannot be cancelled.", "Reserved quantities become available for a replacement draft invoice on the source order. This does not reverse a posted bill or move cash."),
        new("Apply", "Apply receipt", "Match posted customer cash to this bill", "Allocate an existing posted receipt to this posted invoice. The graph checks the customer, dates and available balances. This creates no new GL entry.", "Review the remaining invoice balance. Apply more posted funds if partly settled; a zero balance means this invoice is settled, not that the source order is complete.")
    ];
    public OperationForm SelectedOperation => OperationForms.FirstOrDefault(form => form.Action == Input.Action) ?? OperationForms[0];

    public WorkflowHint NextStep => Invoice.Status switch
    {
        DocumentStatus.Draft => new("Review and post the draft bill",
            "A draft is a proposed bill, not yet a posted customer receivable. Review the lines and dates. Post when correct, or cancel the draft if it was prepared in error.",
            "./Details", Invoice.Id, "Post"),
        DocumentStatus.Cancelled => new("Return to the source order",
            "This draft was cancelled and its reserved quantities were released. Prepare a replacement invoice from the source order if billing is still needed.",
            "/OrderToCash/Orders/Details", Invoice.SalesOrderId),
        _ when Remaining > 0 => new("Match posted customer cash to the invoice",
            "This invoice is posted but still has an open balance. If a posted receipt already exists, apply it here. Otherwise record and post one first, then return. Posting a bill and settling it are different steps.",
            "./Details", Invoice.Id, "Apply"),
        _ => new("This invoice is settled; check the source order",
            "The invoice balance is zero. That does not prove the order is fully shipped and billed. Review the source order; closing it is a separate operation.",
            "/OrderToCash/Orders/Details", Invoice.SalesOrderId)
    };

    public sealed class InvoiceInput
    {
        public Guid CommandId { get; set; }
        [Required] public string Action { get; set; } = "Post";
        public DateOnly? Date { get; set; }
        [StringLength(50)] public string? ReceiptNumber { get; set; }
        public decimal Amount { get; set; }
        [StringLength(1000)] public string? Reason { get; set; }
    }
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct, string? operation = null)
    {
        if (operation is not null && !OperationForms.Any(form => form.Action == operation)) return BadRequest();
        Input = new() { CommandId = Guid.NewGuid(), Date = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), Action = operation ?? "Post" };
        if (!await Load(id, ct)) return NotFound();
        if (operation is null && Invoice.Status == DocumentStatus.Posted) Input.Action = "Apply";
        return Page();
    }
    public async Task<IActionResult> OnPostAsync(Guid id, CancellationToken ct)
    {
        if (!await Load(id, ct)) return NotFound();
        if (!ModelState.IsValid) return Page();
        var saved = await TryWriteAsync(async () =>
        {
            if (Input.CommandId == Guid.Empty) throw new ArgumentException("Reload the operation form.");
            var workflow = await processes.Sales(Input.Action == "Post", ct);
            DateOnly Date() => Input.Date is { } date && date != default ? date : throw new ArgumentException("An accounting/application date is required.");
            switch (Input.Action)
            {
                case "Post": await workflow.PostInvoice(id, Date(), ct); break;
                case "Cancel": await workflow.CancelDraftInvoice(Input.CommandId, id, Input.Reason ?? "", ct); break;
                case "Apply":
                    var number = Input.ReceiptNumber?.Trim();
                    var fund = await db.Receipts.AsNoTracking().SingleOrDefaultAsync(r => r.Number == number, ct)
                        ?? throw new ArgumentException("Receipt number was not found.");
                    await workflow.ApplyReceipt(Input.CommandId, id, fund.Id, Input.Amount, Date(), ct); break;
                default: throw new ArgumentException("Unknown invoice action.");
            }
        });
        if (saved) return RedirectToPage(new { id });
        await Load(id, ct);
        return Page();
    }
    private async Task<bool> Load(Guid id, CancellationToken ct)
    {
        Invoice = (await db.Invoices.AsNoTracking().Include(i => i.Lines).Include(i => i.Taxes).SingleOrDefaultAsync(i => i.Id == id, ct))!;
        if (Invoice is null) return false;
        var order = await sales.SalesOrders.AsNoTracking().Include(o => o.Lines)
            .SingleOrDefaultAsync(o => o.Id == Invoice.SalesOrderId, ct);
        SourceOrderNumber = order?.Number;
        var taxIds = Invoice.Taxes.Select(t => t.SalesOrderTaxId).ToArray();
        var taxes = await sales.Taxes.AsNoTracking()
            .Where(t => t.SalesOrderId == Invoice.SalesOrderId && taxIds.Contains(t.Id)).ToListAsync(ct);
        TaxLabels = taxes.ToDictionary(t => t.Id, t =>
            (t.SalesOrderLineId is { } lineId
                ? order?.Lines.SingleOrDefault(l => l.Id == lineId) is { } line ? "Line " + line.LineNumber : "Unavailable order line"
                : "Shipping") + " · " + t.Jurisdiction + " · " + t.TaxType);
        Applications = await (from application in db.Applications.AsNoTracking()
            join receipt in db.Receipts.AsNoTracking() on application.ReceiptId equals receipt.Id
            where application.InvoiceId == id
            orderby application.ApplicationDate, application.Id
            select new ApplicationRow(receipt.Id, receipt.Number, application.ApplicationDate, application.Amount)).ToListAsync(ct);
        var receipts = await db.Receipts.AsNoTracking()
            .Where(r => r.CustomerId == Invoice.CustomerId && r.Status == DocumentStatus.Posted)
            .Select(r => new
            {
                r.Number,
                Remaining = r.Amount - (db.Applications.Where(a => a.ReceiptId == r.Id).Sum(a => (decimal?)a.Amount) ?? 0m)
            })
            .Where(r => r.Remaining > 0)
            .OrderBy(r => r.Number)
            .ToListAsync(ct);
        Receipts = receipts.Select(r => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem(
            r.Number + " · " + r.Remaining.ToString("N2") + " available", r.Number)).ToList();
        return true;
    }
}
