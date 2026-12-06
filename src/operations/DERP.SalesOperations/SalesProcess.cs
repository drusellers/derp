using DERP.Abstractions;
using DERP.Receivables;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record LineBilling(Guid OrderLineId, decimal Ordered, decimal Reserved, decimal Posted)
{
    public decimal Available => Ordered - Reserved - Posted;
}
public sealed record ApplicationLink(Guid Id, Guid ReceiptId, string ReceiptNumber, Guid? ReceiptJournalId,
    decimal Amount, DateOnly EffectiveDate);
public sealed record InvoiceLink(Guid Id, string Number, DocumentStatus Status, Guid? JournalId,
    decimal Total, decimal Applied, IReadOnlyList<ApplicationLink> Applications)
{
    public decimal? Remaining => Status == DocumentStatus.Posted ? Total - Applied : null;
}
public sealed record OrderFlow(Guid OrderId, string Number, OrderStatus Lifecycle,
    string Billing, string Settlement, IReadOnlyList<LineBilling> Lines, IReadOnlyList<InvoiceLink> Invoices);

public sealed partial class SalesAccounting
{
    /// <summary>Transport-neutral discovery. HTTP exposure belongs to the common API layer, not entity CRUD.</summary>
    public static IReadOnlyList<ProcessOperation> Operations { get; } = Array.AsReadOnly(new ProcessOperation[]
    {
        new("QuoteOrderFreight", "Draft order", "Simulated freight receipt", "Snapshot origin, destination and a fixed service; invalidate tax"),
        new("SetOrderDelivery", "Draft order", "Draft order", "Snapshot customer addresses and freight; invalidate prior tax"),
        new("CalculateOrderTax", "Draft order", "Tax calculation evidence", "Quote through the configured provider; atomically retain components and totals"),
        new("ScheduleOrderLine", "Draft / Accepted order", "Line schedule", "Set need date and fulfillment warehouse; no stock reservation"),
        new("ShipOrder", "Accepted order", "Shipment + Stock issues", "Ship selected quantities atomically; no COGS yet"),
        new("AssignOrderPayment", "Posted receipt", "Order funding", "Assign on-account cash to one order; no new GL entry"),
        new("CreateOrder", "None", "Draft order", "Capture intent; no accounting effect"),
        new("AddOrderLine", "Draft order", "Draft order", "Add agreed quantities; snapshot an explicit price or the item standard price when omitted"),
        new("ChangeOrderLine", "Draft order", "Draft order", "Correct an agreed line"),
        new("RemoveOrderLine", "Draft order", "Draft order", "Delete a line without retained tax references; reprice the order"),
        new("SubmitOrder", "Draft order", "Pending approval", "Validate and submit for explicit review", OrderGraph("SubmitOrder")),
        new("ApproveOrder", "Pending approval", "Accepted order", "Recheck policy and record approval", OrderGraph("ApproveOrder")),
        new("ReturnOrder", "Pending approval", "Rejected order", "Return for changes with a reason", OrderGraph("ReturnOrder")),
        new("WithdrawOrder", "Pending approval", "Draft order", "Withdraw the submitted revision", OrderGraph("WithdrawOrder")),
        new("SaveOrderDraft", "Draft order", "Draft order", "Atomically save header and lines", OperationGraph("SaveOrderDraft")),
        new("ReviseOrder", "Rejected order", "Draft order", "Allow corrections", OrderGraph("ReviseOrder")),
        new("CancelOrder", "Draft / Rejected / Accepted order", "Cancelled order", "Withdraw intent; requires no active invoices or shipments", OrderGraph("CancelOrder")),
        new("CloseOrder", "Accepted order", "Closed order", "Finish sales processing; payment not required", OrderGraph("CloseOrder")),
        new("PrepareInvoice", "Accepted order", "Draft invoice", "Snapshot order and reserve quantities"),
        new("CancelDraftInvoice", "Draft invoice", "Cancelled invoice", "Retain history and release reservations"),
        new("PostInvoice", "Draft invoice", "Posted invoice + posted GL journal", "Atomically debit AR / credit revenue"),
        new("RecordReceipt", "Customer", "Draft receipt", "Record customer payment"),
        new("PostReceipt", "Draft receipt", "Posted receipt + posted GL journal", "Atomically debit cash / credit AR"),
        new("ApplyReceipt", "Posted invoice + posted receipt", "Receipt application", "Allocate settlement; no GL effect")
    }.Select(o => o with { Graph = OperationGraph(o.Verb) }).ToArray());

    public Task<Receipt> RecordReceipt(Guid receiptId, Guid customerId, DateOnly receiptDate, decimal amount,
        string reference, CancellationToken ct = default) => CreateReceipt(receiptId, customerId, receiptDate, amount, reference, ct);

    public Task<Receipt> RecordReceipt(Guid receiptId, Guid customerId, DateOnly receiptDate, decimal amount,
        string reference, Guid? sourceOrderId, CancellationToken ct = default) =>
        CreateReceipt(receiptId, customerId, receiptDate, amount, reference, sourceOrderId, ct);

    /// <summary>Current document lineage and independently derived billing/settlement progress. Not an as-of report.</summary>
    public Task<OrderFlow> OrderLineage(Guid orderId, CancellationToken ct = default) => Run(async session =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await session.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var invoices = await session.Receivables.Invoices.Where(i => i.SalesOrderId == orderId)
            .Include(i => i.Lines).OrderBy(i => i.Number).ToListAsync(ct);
        // A caller who cannot see accounting details must not receive them through order lineage.
        foreach (var invoice in invoices) await RequirePermission("ReadInvoice", invoice.Id, ct);
        var ids = invoices.Select(i => i.Id).ToArray();
        var apps = await session.Receivables.Applications.Where(a => ids.Contains(a.InvoiceId)).ToListAsync(ct);
        var receiptIds = apps.Select(a => a.ReceiptId).Distinct().ToArray();
        foreach (var receiptId in receiptIds) await RequirePermission("ReadReceipt", receiptId, ct);
        var receipts = await session.Receivables.Receipts.Where(r => receiptIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, ct);
        var lines = order.Lines.OrderBy(l => l.LineNumber).Select(l => new LineBilling(l.Id, l.Quantity,
            invoices.Where(i => i.Status == DocumentStatus.Draft).SelectMany(i => i.Lines).Where(il => il.SalesOrderLineId == l.Id).Sum(il => il.Quantity),
            invoices.Where(i => i.Status == DocumentStatus.Posted).SelectMany(i => i.Lines).Where(il => il.SalesOrderLineId == l.Id).Sum(il => il.Quantity))).ToArray();
        var links = invoices.Select(i => new InvoiceLink(i.Id, i.Number, i.Status, i.JournalEntryId, i.Total,
            apps.Where(a => a.InvoiceId == i.Id).Sum(a => a.Amount), apps.Where(a => a.InvoiceId == i.Id)
                .Select(a => new ApplicationLink(a.Id, a.ReceiptId, receipts[a.ReceiptId].Number,
                    receipts[a.ReceiptId].JournalEntryId, a.Amount, a.ApplicationDate)).ToArray())).ToArray();
        var posted = links.Where(i => i.Status == DocumentStatus.Posted).ToArray();
        var settlement = posted.Length == 0 ? "NotBilled" : posted.All(i => i.Remaining == 0) ? "Settled"
            : posted.Any(i => i.Applied > 0) ? "PartiallySettled" : "Unsettled";
        var billing = lines.Length > 0 && lines.All(l => l.Posted == l.Ordered) ? "FullyInvoiced"
            : lines.Any(l => l.Posted > 0) ? "PartiallyInvoiced" : "NotInvoiced";
        return new OrderFlow(order.Id, order.Number, order.Status, billing, settlement, lines, links);
    }, ct);
}
